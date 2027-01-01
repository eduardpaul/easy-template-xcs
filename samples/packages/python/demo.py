"""Fills a template with the published easytemplate package from PyPI, and checks the result.

    python -m venv .venv && .venv/bin/pip install -r requirements.txt     (Windows: .venv\\Scripts\\pip)
    .venv/bin/python demo.py

Writes out/demo.docx, and exits with 1 when anything is not as expected.
"""

import sys
from pathlib import Path

import easytemplate
from easytemplate import Document

HERE = Path(__file__).resolve().parent
FIXTURES = HERE.parents[2] / "tests" / "fixtures"
OUT = HERE / "out"
failures = []


def check(condition, what):
    print(("ok    " if condition else "FAIL  ") + what)
    if not condition:
        failures.append(what)


OUT.mkdir(exist_ok=True)
print("easytemplate", easytemplate.version())

# A loop.
with Document.open(FIXTURES / "files" / "loop - simple.docx") as template:
    docx = template.process({"loop_prop": [{"simple_prop": "first"}, {"simple_prop": "second"}]})
with Document.open(docx) as filled:
    check(filled.text() == "first!second!", "a loop is filled")

# An image, into a file.
image = {
    "_type": "image",
    "source": (FIXTURES / "res" / "panda1.jpg").read_bytes(),
    "format": "image/jpeg",
    "width": 200,
    "height": 120,
}
with Document.open(FIXTURES / "files" / "simple.docx") as template:
    template.process_file(OUT / "demo.docx", {"simple_prop": image})
with Document.open(OUT / "demo.docx") as filled:
    check("<w:drawing>" in filled.xml(), "an image is placed")
    check(not filled.tags(), "no tag is left in out/demo.docx")

print("all checks passed" if not failures else f"{len(failures)} checks failed")
sys.exit(1 if failures else 0)
