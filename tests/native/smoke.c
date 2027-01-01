/*
 * C smoke test of the native library: proves that include/easytemplate.h compiles as C, that a C program links against
 * the library (the import library on Windows, the shared object elsewhere) and that the calls behave.
 *
 *   Linux/macOS:  cc tests/native/smoke.c -Iinclude -Lartifacts/native/<rid> -leasytemplate -o smoke
 *                 LD_LIBRARY_PATH=artifacts/native/<rid> ./smoke "tests/fixtures/files/loop - simple.docx" [out-dir]
 *   Windows:      cl tests\native\smoke.c /Iinclude artifacts\native\win-x64\easytemplate.lib
 *                 (run it with easytemplate.dll next to smoke.exe or on the PATH)
 */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "easytemplate.h"

static int checks = 0;
static int failures = 0;

static void check(int condition, const char* what)
{
    checks++;
    if (!condition)
    {
        failures++;
        const char* message = easytemplate_last_error_message();
        printf("FAILED: %s (last error: %s)\n", what, message ? message : "none");
    }
}

static int contains(const char* text, const char* part)
{
    return text != NULL && strstr(text, part) != NULL;
}

static uint8_t* read_file(const char* path, size_t* length)
{
    FILE* file = fopen(path, "rb");
    if (!file)
    {
        return NULL;
    }
    fseek(file, 0, SEEK_END);
    long size = ftell(file);
    fseek(file, 0, SEEK_SET);
    uint8_t* data = (uint8_t*)malloc((size_t)size);
    *length = fread(data, 1, (size_t)size, file);
    fclose(file);
    return data;
}

int main(int argc, char** argv)
{
    if (argc < 2)
    {
        printf("usage: smoke <loop - simple.docx> [out-dir]\n");
        return 2;
    }

    check(easytemplate_abi_version() == EASYTEMPLATE_ABI_VERSION, "ABI version matches the header");
    check(easytemplate_version() != NULL && strlen(easytemplate_version()) > 0, "the library has a version");

    /* ---- Opening and reading ------------------------------------------------------------------------------- */

    size_t length = 0;
    uint8_t* file = read_file(argv[1], &length);
    check(file != NULL && length > 0, "the fixture is readable");

    easytemplate_document document = 0;
    check(easytemplate_document_open(file, length, &document) == EASYTEMPLATE_OK && document != 0, "open from memory");
    free(file);

    char* json = NULL;
    check(easytemplate_document_tags(document, NULL, &json) == EASYTEMPLATE_OK && json != NULL, "tags");
    check(contains(json, "\"name\":\"loop_prop\"") && contains(json, "\"disposition\":\"open\""), "the loop is listed");
    easytemplate_free(json);

    char* text = NULL;
    check(easytemplate_document_text(document, NULL, &text) == EASYTEMPLATE_OK && contains(text, "{simple_prop}"), "the text of the main part");
    easytemplate_free(text);
    check(easytemplate_document_text(document, "nope", &text) == EASYTEMPLATE_ERR_INVALID_ARGUMENT && text == NULL, "an unknown part is INVALID_ARGUMENT");

    char* xml = NULL;
    check(easytemplate_document_xml(document, "main", &xml) == EASYTEMPLATE_OK && contains(xml, "<w:document"), "the XML of the main part");
    easytemplate_free(xml);

    /* ---- Processing ---------------------------------------------------------------------------------------- */

    const char* data = "{ \"loop_prop\": [ { \"simple_prop\": \"first \xc3\xb1\" }, { \"simple_prop\": \"second\" } ] }";
    uint8_t* docx = NULL;
    size_t docx_length = 0;
    check(easytemplate_document_process(document, data, NULL, &docx, &docx_length) == EASYTEMPLATE_OK && docx_length > 0, "process to memory");
    check(docx != NULL && memcmp(docx, "PK", 2) == 0, "the result is a zip package");

    easytemplate_document filled = 0;
    check(easytemplate_document_open(docx, docx_length, &filled) == EASYTEMPLATE_OK, "open the result");
    easytemplate_free(docx);
    check(easytemplate_document_text(filled, NULL, &text) == EASYTEMPLATE_OK && contains(text, "first \xc3\xb1!") && contains(text, "second!"),
          "the result has the data, as UTF-8");
    easytemplate_free(text);
    easytemplate_document_close(filled);

    check(easytemplate_document_text(document, NULL, &text) == EASYTEMPLATE_OK && contains(text, "{simple_prop}"), "the template is unchanged");
    easytemplate_free(text);

    const char* out_dir = argc > 2 ? argv[2] : ".";
    char path[1024];
    snprintf(path, sizeof path, "%s/smoke.docx", out_dir);
    check(easytemplate_document_process_file(document, data, "{\"skipEmptyTags\":true}", path) == EASYTEMPLATE_OK, "process to a file");
    check(easytemplate_document_open_file(path, &filled) == EASYTEMPLATE_OK && filled != 0, "open the written file");
    easytemplate_document_close(filled);

    /* ---- Failures ------------------------------------------------------------------------------------------ */

    check(easytemplate_document_process(document, "{ not json", NULL, &docx, &docx_length) == EASYTEMPLATE_ERR_INVALID_ARGUMENT, "malformed JSON is INVALID_ARGUMENT");
    check(docx == NULL && docx_length == 0, "out parameters are cleared on failure");
    check(easytemplate_last_error_code() == EASYTEMPLATE_ERR_INVALID_ARGUMENT && easytemplate_last_error_message() != NULL, "the failure is explained");
    check(easytemplate_document_tags(document, NULL, &json) == EASYTEMPLATE_OK && easytemplate_last_error_code() == EASYTEMPLATE_OK, "a success clears the last error");
    easytemplate_free(json);

    check(easytemplate_document_process(document, NULL, "{\"delimiters\":{\"containerTagClose\":\"@\"}}", &docx, &docx_length) == EASYTEMPLATE_ERR_TEMPLATE_SYNTAX,
          "a loop that is not closed is TEMPLATE_SYNTAX");
    check(easytemplate_document_process(document, "{\"loop_prop\":[{\"simple_prop\":{\"_type\":\"nope\"}}]}", NULL, &docx, &docx_length) == EASYTEMPLATE_ERR_TEMPLATE_DATA,
          "an unknown content type is TEMPLATE_DATA");
    check(easytemplate_document_open((const uint8_t*)"nope", 4, &filled) == EASYTEMPLATE_ERR_INVALID_FORMAT && filled == 0, "garbage is INVALID_FORMAT");
    check(easytemplate_document_open_file(NULL, &filled) == EASYTEMPLATE_ERR_INVALID_ARGUMENT, "a NULL path is INVALID_ARGUMENT");
    check(easytemplate_document_open_file("\xff\xfe.docx", &filled) == EASYTEMPLATE_ERR_INVALID_ARGUMENT, "a path that is not UTF-8 is INVALID_ARGUMENT");
    check(easytemplate_document_open_file("/does/not/exist.docx", &filled) == EASYTEMPLATE_ERR_IO, "a missing file is IO");

    easytemplate_document_close(document);
    easytemplate_document_close(document);
    check(easytemplate_document_tags(document, NULL, &json) == EASYTEMPLATE_ERR_INVALID_HANDLE, "a closed handle is INVALID_HANDLE");
    easytemplate_free(NULL);

    printf("%d checks, %d failed\n", checks, failures);
    return failures == 0 ? 0 : 1;
}
