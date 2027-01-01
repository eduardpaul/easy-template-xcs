/// Generate Word documents (.docx) from templates, through the Native AOT build of the Easy.Template.XCS library.
///
/// ```dart
/// final template = TemplateDocument.open('template.docx');
/// try {
///   template.processFile('out.docx', {
///     'name': 'Ana Pérez',
///     'items': [{'price': 10}, {'price': 20}],
///   });
/// } finally {
///   template.close();
/// }
/// ```
library;

export 'src/document.dart' show TemplateDocument;
export 'src/ffi/bindings.g.dart' show EasyTemplateStatus, easyTemplateAbiVersion;
export 'src/library.dart' show EasyTemplate, TemplateException;
