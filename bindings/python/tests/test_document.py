"""Runs against the native library in artifacts/native/<rid> (dotnet publish src/Easy.Template.XCS.Native -c Release
-r <rid>) and the fixtures every binding shares.

    python -m unittest discover -s bindings/python/tests

With EASYTEMPLATE_TEST_INSTALLED=1 the tests import the installed package (a wheel and the library it carries) instead
of bindings/python/src; the fixtures are still read from this checkout.
"""

import base64
import gc
import os
import sys
import tempfile
import threading
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
INSTALLED = os.environ.get("EASYTEMPLATE_TEST_INSTALLED") == "1"
if not INSTALLED:
    sys.path.insert(0, str(ROOT / "bindings" / "python" / "src"))

import easytemplate  # noqa: E402
from easytemplate import Document, Status, TemplateError  # noqa: E402

TEMPLATES = ROOT / "tests" / "fixtures" / "files"
SIMPLE = TEMPLATES / "simple.docx"
LOOP = TEMPLATES / "loop - simple.docx"
PANDA = ROOT / "tests" / "fixtures" / "res" / "panda1.jpg"


def text_of(docx: bytes, part: str = "main") -> str:
    with Document.open(docx) as doc:
        return doc.text(part)


class LibraryTests(unittest.TestCase):
    def test_the_library_loads_and_reports_its_version(self):
        self.assertRegex(easytemplate.version(), r"^\d+\.\d+\.\d+")

    def test_the_package_reports_its_version(self):
        from importlib import metadata

        if INSTALLED:
            self.assertEqual(easytemplate.__version__, metadata.version("easytemplate"))
        else:
            self.assertIsInstance(easytemplate.__version__, str)
        self.assertEqual(easytemplate.ABI_VERSION, 1)
        self.assertTrue(os.path.isfile(easytemplate.library_path()), easytemplate.library_path())

    @unittest.skipUnless(INSTALLED and not os.environ.get("EASYTEMPLATE_LIBRARY"), "testing the installed package")
    def test_the_installed_package_is_tested_with_the_library_it_carries(self):
        package = Path(easytemplate.__file__).resolve().parent
        self.assertNotEqual(package, (ROOT / "bindings" / "python" / "src" / "easytemplate").resolve())
        self.assertEqual(Path(easytemplate.library_path()).resolve().parent, package / "_lib")

    def test_a_second_library_is_refused(self):
        easytemplate.load()
        with self.assertRaises(TemplateError) as raised:
            easytemplate.load(os.path.join(tempfile.gettempdir(), "another-easytemplate.dll"))
        self.assertEqual(raised.exception.code, Status.INVALID_OPERATION)


class DocumentTests(unittest.TestCase):
    def test_a_template_is_opened_and_its_tags_are_listed(self):
        for source in (LOOP, str(LOOP), LOOP.read_bytes(), bytearray(LOOP.read_bytes())):
            with Document.open(source) as doc:
                tags = doc.tags()
                self.assertEqual([tag["name"] for tag in tags], ["loop_prop", "simple_prop", "loop_prop"])
                self.assertEqual([tag["disposition"] for tag in tags], ["open", "selfClosed", "close"])
                self.assertEqual(doc.text(), "{#loop_prop}{simple_prop}!{/loop_prop}")

    def test_text_and_loops_are_filled_and_the_template_stays_as_it_was(self):
        with Document.open(LOOP) as doc:
            first = doc.process({"loop_prop": [{"simple_prop": "first ñ €"}, {"simple_prop": 2}]})
            second = doc.process('{"loop_prop":[{"simple_prop":"json"}]}')
            self.assertEqual(text_of(first), "first ñ €!2!")
            self.assertEqual(text_of(second), "json!")
            self.assertEqual(len(doc.tags()), 3)

    def test_headers_and_footers_are_filled(self):
        with Document.open(TEMPLATES / "header and footer.docx") as doc:
            docx = doc.process({"my body": "body", "my header": "top", "my footer": "bottom"})
        self.assertIn("top", text_of(docx, "headers"))
        self.assertIn("bottom", text_of(docx, "footers"))
        with Document.open(docx) as doc:
            self.assertTrue(doc.xml().startswith("<w:document"))
            self.assertTrue(doc.xml("headers").startswith("<w:hdr"))

    def test_options(self):
        with Document.open(SIMPLE) as doc:
            self.assertEqual(text_of(doc.process({}, {"skipEmptyTags": True})), "{simple_prop}")
            self.assertEqual(text_of(doc.process(None)).strip(), "")
        options = {"delimiters": {"tagStart": "{{", "tagEnd": "}}"}}
        with Document.open(TEMPLATES / "custom delimiters.docx") as doc:
            tags = doc.tags(options)
            self.assertTrue(tags and all(tag["rawText"].startswith("{{") for tag in tags))
            self.assertIn("changed", text_of(doc.process({tag["name"]: "changed" for tag in tags}, options)))

    def test_images_links_and_raw_xml(self):
        panda = PANDA.read_bytes()
        with Document.open(SIMPLE) as doc:
            sizes = set()
            for source in (panda, memoryview(panda), base64.b64encode(panda).decode("ascii")):
                image = {"_type": "image", "source": source, "format": "image/jpeg", "width": 100, "height": 50}
                docx = doc.process({"simple_prop": image})
                sizes.add(len(docx))
                with Document.open(docx) as filled:
                    self.assertIn("<w:drawing>", filled.xml())
            self.assertEqual(len(sizes), 1)

            link = {"_type": "link", "text": "Home", "target": "https://example.com/"}
            with Document.open(doc.process({"simple_prop": link})) as filled:
                self.assertIn("<w:hyperlink", filled.xml())

            run = '<w:r xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:t>raw</w:t></w:r>'
            self.assertIn("rawraw", text_of(doc.process({"simple_prop": {"_type": "rawXml", "xml": [run, run]}})))

    def test_a_template_is_filled_into_a_file(self):
        with tempfile.TemporaryDirectory() as folder, Document.open(SIMPLE) as doc:
            path = Path(folder) / "salida ñ.docx"
            doc.process_file(path, {"simple_prop": "on disk"})
            self.assertEqual(text_of(path.read_bytes()), "on disk")

            never = Path(folder) / "never.docx"
            with self.assertRaises(TemplateError):
                doc.process_file(never, "{")
            self.assertFalse(never.exists())

    def test_failures_are_template_errors_with_the_status_of_the_library(self):
        def fails(code, action, *arguments):
            with self.assertRaises(TemplateError) as raised:
                action(*arguments)
            self.assertEqual(raised.exception.code, code, str(raised.exception))
            return str(raised.exception)

        fails(Status.INVALID_FORMAT, Document.open, b"nope")
        fails(Status.IO, Document.open, TEMPLATES / "nope.docx")
        fails(Status.INVALID_ARGUMENT, Document.open, 42)
        with Document.open(LOOP) as doc:
            fails(Status.INVALID_ARGUMENT, doc.process, "{ not json")
            fails(Status.INVALID_ARGUMENT, doc.process, ["no"])
            fails(Status.INVALID_ARGUMENT, doc.process, {"loop_prop": object()})
            fails(Status.INVALID_ARGUMENT, doc.process, {"loop_prop": float("nan")})
            self.assertIn("skipEmptyTag", fails(Status.INVALID_ARGUMENT, doc.process, {}, {"skipEmptyTag": True}))
            fails(Status.INVALID_ARGUMENT, doc.text, "nope")
            self.assertIn("loop_prop", fails(Status.TEMPLATE_SYNTAX, doc.process, {}, {"delimiters": {"containerTagClose": "@"}}))
            fails(Status.TEMPLATE_DATA, doc.process, {"loop_prop": [{"simple_prop": {"_type": "nope"}}]})

    def test_a_closed_document_refuses_to_work(self):
        doc = Document.open(SIMPLE)
        self.assertFalse(doc.closed)
        doc.close()
        doc.close()
        self.assertTrue(doc.closed)
        with self.assertRaises(TemplateError) as raised:
            doc.tags()
        self.assertEqual(raised.exception.code, Status.INVALID_HANDLE)

    def test_a_forgotten_document_is_released(self):
        from easytemplate._native import native
        import ctypes

        doc = Document.open(SIMPLE)
        handle = doc._handle
        del doc
        gc.collect()
        self.assertEqual(native().easytemplate_document_tags(handle, None, ctypes.byref(ctypes.c_void_p())), Status.INVALID_HANDLE)

    def test_one_template_is_filled_from_many_threads(self):
        texts = {}
        with Document.open(LOOP) as doc:

            def work(index):
                texts[index] = text_of(doc.process({"loop_prop": [{"simple_prop": index}]}))

            threads = [threading.Thread(target=work, args=(index,)) for index in range(16)]
            for thread in threads:
                thread.start()
            for thread in threads:
                thread.join()
        self.assertEqual(texts, {index: f"{index}!" for index in range(16)})


if __name__ == "__main__":
    unittest.main()
