// dart run example/main.dart <template.docx> <output.docx>
//
// Lists the tags of a template, and fills it: every simple tag with its own name, every loop with two items.
import 'package:easytemplate/easytemplate.dart';

void main(List<String> args) {
  if (args.length < 2) {
    print('usage: dart run example/main.dart <template.docx> <output.docx>');
    return;
  }
  try {
    final template = TemplateDocument.open(args[0]);
    try {
      final data = <String, Object?>{};
      final open = <Map<String, Object?>>[data];
      for (final tag in template.tags()) {
        final name = tag['name'] as String;
        switch (tag['disposition']) {
          case 'open':
            final item = <String, Object?>{};
            open.last[name] = [item, item];
            open.add(item);
          case 'close':
            open.removeLast();
          default:
            open.last[name] = name;
        }
      }
      template.processFile(args[1], data);
      print('${args[1]}: $data');
    } finally {
      template.close();
    }
  } on TemplateException catch (error) {
    print('failed (${error.code}): ${error.message}');
  }
}
