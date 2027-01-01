/*
 * easytemplate.h - C API of the Easy.Template.XCS library (the Native AOT build of src/Easy.Template.XCS.Native).
 *
 * Generate Word documents (.docx) from templates.
 *
 * This header is the source of truth for the ABI. The low-level tables of the Node, Python and Dart bindings are
 * generated from it (tools/Easy.Template.XCS.AbiGen), and tests/Easy.Template.XCS.Abi.Tests fails when it and the
 * exports of the library disagree. To add a function: declare it here, export it in
 * src/Easy.Template.XCS.Native/NativeExports.cs, then run
 *   dotnet run --project tools/Easy.Template.XCS.AbiGen
 *
 * Conventions
 *   - Functions return EASYTEMPLATE_OK or a negative EASYTEMPLATE_ERR_* code; results come back through out parameters,
 *     which are set to NULL / 0 on failure. After a failure, easytemplate_last_error_message() explains.
 *   - Strings are UTF-8 and NUL-terminated. Text that is not valid UTF-8 is refused (EASYTEMPLATE_ERR_INVALID_ARGUMENT).
 *   - Buffers are a pointer and a length in bytes.
 *   - Strings and buffers handed out through out parameters belong to the caller: release them with
 *     easytemplate_free(). Strings returned directly (version, last error message) belong to the library.
 *   - A document never changes, so a handle may be used from any number of threads at once. Handles are never
 *     reused, so closing one twice is harmless.
 *   - Structured arguments and results are JSON with camelCase names.
 *   - Options may be NULL or "" for the defaults. They are
 *       {"skipEmptyTags":false, "maxXmlDepth":20, "delimiters":{"tagStart":"{", "tagEnd":"}",
 *        "containerTagOpen":"#", "containerTagClose":"/", "tagOptionsStart":"[", "tagOptionsEnd":"]"}}
 *     and any of them may be left out.
 */
#ifndef EASYTEMPLATE_H
#define EASYTEMPLATE_H

#include <stddef.h>
#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

#if defined(_WIN32)
#define EASYTEMPLATE_API __declspec(dllimport)
#else
#define EASYTEMPLATE_API
#endif

/* Bumped on any breaking change to this header. Additions keep it. */
#define EASYTEMPLATE_ABI_VERSION 1

#define EASYTEMPLATE_OK 0
/* An unexpected failure; the message names it. */
#define EASYTEMPLATE_ERR_FAILED (-1)
/* The handle is not an open document. */
#define EASYTEMPLATE_ERR_INVALID_HANDLE (-2)
/* An argument is missing or malformed. */
#define EASYTEMPLATE_ERR_INVALID_ARGUMENT (-3)
/* The input is not a usable .docx file. */
#define EASYTEMPLATE_ERR_INVALID_FORMAT (-4)
/* The operation is not valid now. */
#define EASYTEMPLATE_ERR_INVALID_OPERATION (-5)
/* Reading or writing a file failed. */
#define EASYTEMPLATE_ERR_IO (-6)
/* The tags of the template are wrong: a delimiter or a loop is not closed, for example. */
#define EASYTEMPLATE_ERR_TEMPLATE_SYNTAX (-7)
/* The data does not fit the template: an unknown content type, an image without a format. */
#define EASYTEMPLATE_ERR_TEMPLATE_DATA (-8)

/* Opaque document handle; 0 is never a document. */
typedef intptr_t easytemplate_document;

/* ---- Library ---------------------------------------------------------------------------------------------- */

/* ABI version of the loaded library; compare with EASYTEMPLATE_ABI_VERSION before calling anything else. */
EASYTEMPLATE_API int32_t easytemplate_abi_version(void);

/* Version of the library, e.g. "1.0.0". Owned by the library. */
EASYTEMPLATE_API const char* easytemplate_version(void);

/* Code of the last call on this thread: EASYTEMPLATE_OK unless it failed. */
EASYTEMPLATE_API int32_t easytemplate_last_error_code(void);

/* Why the last call on this thread failed, or NULL if it did not. Owned by the library; valid until the next
   call on this thread. */
EASYTEMPLATE_API const char* easytemplate_last_error_message(void);

/* Releases a string or buffer the library handed out. NULL is ignored. */
EASYTEMPLATE_API void easytemplate_free(void* pointer);

/* ---- Documents -------------------------------------------------------------------------------------------- */

/* Opens a .docx file held in memory: a template, or any other document. The bytes are copied. */
EASYTEMPLATE_API int32_t easytemplate_document_open(const uint8_t* data, size_t length, easytemplate_document* document);

/* Opens a .docx file. */
EASYTEMPLATE_API int32_t easytemplate_document_open_file(const char* path, easytemplate_document* document);

/* Releases a document. Closing a handle twice, or 0, does nothing. */
EASYTEMPLATE_API void easytemplate_document_close(easytemplate_document document);

/* ---- Reading ---------------------------------------------------------------------------------------------- */

/* Lists the tags of the main document, the headers and the footers, in order, as JSON:
     [{"name":"items", "rawText":"{#items [loopOver: \"row\"]}", "disposition":"open", "placement":"textNode",
       "options":{"loopOver":"row"}}, ...]
   disposition is open, close or selfClosed; placement is textNode or attribute (the alt text of an image). */
EASYTEMPLATE_API int32_t easytemplate_document_tags(easytemplate_document document, const char* options_json, char** json);

/* The text of a part of the document: "main" (also NULL), "headers" or "footers" (all of them, a blank line
   apart). */
EASYTEMPLATE_API int32_t easytemplate_document_text(easytemplate_document document, const char* part, char** text);

/* The XML of a part of the document: "main" (also NULL), or the first of "headers" or "footers"; "" when the
   document has none. */
EASYTEMPLATE_API int32_t easytemplate_document_xml(easytemplate_document document, const char* part, char** xml);

/* ---- Processing ------------------------------------------------------------------------------------------- */

/* Fills the template with JSON data, and receives the new .docx file. The document is not changed: it can be
   processed again with other data. Keys match tag names; images, links and raw XML are objects with a "_type":
     {"name":"Ana", "items":[{"price":10}],
      "logo":{"_type":"image", "source":"<base64>", "format":"image/png", "width":100, "height":50},
      "site":{"_type":"link", "text":"Home", "target":"https://example.com"}}
   NULL or "" is no data: every tag is then empty. */
EASYTEMPLATE_API int32_t easytemplate_document_process(easytemplate_document document, const char* data_json, const char* options_json, uint8_t** data, size_t* length);

/* easytemplate_document_process into a file. Nothing is written when processing fails. */
EASYTEMPLATE_API int32_t easytemplate_document_process_file(easytemplate_document document, const char* data_json, const char* options_json, const char* path);

#ifdef __cplusplus
}
#endif

#endif /* EASYTEMPLATE_H */
