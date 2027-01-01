"""Generate Word documents (.docx) from templates, through the Native AOT build of the Easy.Template.XCS library.

The C API (include/easytemplate.h) is called with ctypes, so there is nothing to compile::

    import easytemplate

    with easytemplate.Document.open("template.docx") as template:
        template.process_file("out.docx", {"name": "Ana", "items": [{"price": 10}, {"price": 20}]})

The native library is found on its own (see ``easytemplate.load``); ``EASYTEMPLATE_LIBRARY`` names another one.
"""

from importlib import metadata as _metadata

from ._abi import ABI_VERSION, Status
from ._document import Document
from ._native import TemplateError, library_path, load, version

try:
    __version__: str = _metadata.version("easytemplate")
    """Version of this package, as installed (``version()`` is the version of the native library it calls)."""
except _metadata.PackageNotFoundError:  # imported from a source checkout, not installed
    __version__ = "0+unknown"

__all__ = ["ABI_VERSION", "Document", "Status", "TemplateError", "library_path", "load", "version"]
