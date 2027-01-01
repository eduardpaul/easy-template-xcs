"""The document API over the C functions."""

from __future__ import annotations

import base64
import ctypes
import json
import os
from collections.abc import Mapping
from typing import Any, Optional, Union, cast

from ._abi import Status
from ._native import TemplateError, check, native, take_bytes, take_text

_Bytes = Union[bytes, bytearray, memoryview]
_Path = Union[str, "os.PathLike[str]"]
#: A JSON argument: a dict that is serialized, or JSON text passed as it is.
_Json = Union[Mapping[str, Any], str]


class Document:
    """A Word document held by the library: a template, or any other.

    Open one with ``Document.open`` and close it with ``close()`` or a ``with`` block; a document that is forgotten is
    released when it is garbage collected. A document never changes: ``process`` returns a new file, so one template
    can be filled any number of times, from any number of threads at once.

    Options are a dict (or JSON text) with any of ``delimiters`` (``tagStart``, ``tagEnd``, ``containerTagOpen``,
    ``containerTagClose``, ``tagOptionsStart``, ``tagOptionsEnd``), ``skipEmptyTags`` (leave tags without data in the
    document, default ``False``) and ``maxXmlDepth`` (default 20). A misspelled option is an error.
    """

    def __init__(self, handle: int):
        self._handle = handle

    # ---- Opening and closing -------------------------------------------------------------------------------------

    @classmethod
    def open(cls, source: Union[_Path, _Bytes]) -> "Document":
        """Opens a .docx file from a path, or from its bytes (which are not kept)."""
        lib = native()
        handle = ctypes.c_ssize_t(0)
        if isinstance(source, (bytes, bytearray, memoryview)):
            data = bytes(source)
            check(lib.easytemplate_document_open(data, len(data), ctypes.byref(handle)))
        elif isinstance(source, (str, os.PathLike)):
            check(lib.easytemplate_document_open_file(_file(source), ctypes.byref(handle)))
        else:
            raise TemplateError("source must be a path or the bytes of a .docx file.", Status.INVALID_ARGUMENT)
        return cls(handle.value)

    @property
    def closed(self) -> bool:
        """Whether ``close()`` was called."""
        return self._handle == 0

    def close(self) -> None:
        """Releases the document. Closing it twice does nothing; any other use of a closed document fails."""
        handle, self._handle = self._handle, 0
        if handle:
            native().easytemplate_document_close(handle)

    def __enter__(self) -> "Document":
        return self

    def __exit__(self, *_: object) -> None:
        self.close()

    def __del__(self) -> None:
        try:
            self.close()
        except Exception:  # the interpreter may be shutting down
            pass

    # ---- Reading -------------------------------------------------------------------------------------------------

    def tags(self, options: Optional[_Json] = None) -> list[dict[str, Any]]:
        """The tags of the body, the headers and the footers, in order: dicts of ``name``, ``rawText``,
        ``disposition`` (``open``, ``close`` or ``selfClosed``), ``placement`` (``textNode``, or ``attribute`` for the
        alt text of an image) and ``options`` (a dict or ``None``)."""
        text = ctypes.c_void_p()
        check(native().easytemplate_document_tags(self._open_handle(), _json(options, "options"), ctypes.byref(text)))
        return cast("list[dict[str, Any]]", json.loads(take_text(text)))

    def text(self, part: str = "main") -> str:
        """The text of the body (``main``), or of all the ``headers`` or ``footers``, a blank line apart."""
        text = ctypes.c_void_p()
        check(native().easytemplate_document_text(self._open_handle(), _text(part, "part"), ctypes.byref(text)))
        return take_text(text)

    def xml(self, part: str = "main") -> str:
        """The XML of the body (``main``), or of the first of ``headers`` or ``footers``; empty when there is none."""
        text = ctypes.c_void_p()
        check(native().easytemplate_document_xml(self._open_handle(), _text(part, "part"), ctypes.byref(text)))
        return take_text(text)

    # ---- Processing ----------------------------------------------------------------------------------------------

    def process(self, data: Optional[_Json], options: Optional[_Json] = None) -> bytes:
        """Fills the template and returns the new .docx file.

        ``data`` is a dict of tag names and values, or JSON text. Images, links and raw XML are dicts with a
        ``_type``; the ``source`` of an image is its bytes, or their base64 text::

            {"name": "Ana", "items": [{"price": 10}],
             "logo": {"_type": "image", "source": Path("logo.png").read_bytes(), "format": "image/png",
                      "width": 100, "height": 50},
             "site": {"_type": "link", "text": "Home", "target": "https://example.com"}}
        """
        result, length = ctypes.c_void_p(), ctypes.c_size_t(0)
        check(
            native().easytemplate_document_process(
                self._open_handle(), _json(data, "data"), _json(options, "options"), ctypes.byref(result), ctypes.byref(length)
            )
        )
        return take_bytes(result, length.value)

    def process_file(self, path: _Path, data: Optional[_Json], options: Optional[_Json] = None) -> None:
        """``process`` into a file. Nothing is written when processing fails."""
        check(native().easytemplate_document_process_file(self._open_handle(), _json(data, "data"), _json(options, "options"), _file(path)))

    def _open_handle(self) -> int:
        if self._handle == 0:
            raise TemplateError("The document is closed.", Status.INVALID_HANDLE)
        return self._handle


def _json(value: Optional[_Json], name: str) -> Optional[bytes]:
    if value is None:
        return None
    if isinstance(value, str):
        return _text(value, name)
    if not isinstance(value, Mapping):
        raise TemplateError(f"{name} must be a dict or JSON text.", Status.INVALID_ARGUMENT)
    try:
        text = json.dumps(value, ensure_ascii=False, allow_nan=False, default=_json_default)
    except (TypeError, ValueError) as error:
        raise TemplateError(f"{name} cannot be written as JSON: {error}", Status.INVALID_ARGUMENT) from error
    return _text(text, name)


def _json_default(value: object) -> Any:
    if isinstance(value, (bytes, bytearray, memoryview)):  # the source of an image
        return base64.b64encode(value).decode("ascii")
    if isinstance(value, Mapping):
        return dict(value)
    raise TypeError(f"{type(value).__name__} is not JSON serializable")


def _text(value: str, name: str) -> bytes:
    if not isinstance(value, str):
        raise TemplateError(f"{name} must be a string.", Status.INVALID_ARGUMENT)
    if "\0" in value:
        raise TemplateError(f"{name} must not contain NUL characters.", Status.INVALID_ARGUMENT)
    return value.encode("utf-8")


def _file(path: _Path) -> bytes:
    if not isinstance(path, (str, os.PathLike)):
        raise TemplateError("path must be a str or os.PathLike.", Status.INVALID_ARGUMENT)
    return _text(os.fspath(path), "path")
