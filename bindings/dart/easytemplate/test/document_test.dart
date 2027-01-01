// Runs against the native library in artifacts/native/<rid> and the fixtures every binding shares: dart test
import 'dart:convert';
import 'dart:io';
import 'dart:isolate';
import 'dart:typed_data';

import 'package:easytemplate/easytemplate.dart';
import 'package:test/test.dart';

/// `tests/fixtures` of the repository, found above the current directory.
final Directory fixtures = () {
  for (var directory = Directory.current; directory.parent.path != directory.path; directory = directory.parent) {
    final candidate = Directory('${directory.path}/tests/fixtures');
    if (File('${candidate.path}/files/simple.docx').existsSync()) return candidate;
  }
  throw StateError('tests/fixtures/files/simple.docx not found above ${Directory.current.path}');
}();

String template(String name) => '${fixtures.path}/files/$name';

Matcher throwsTemplate(int code, [String message = '']) =>
    throwsA(isA<TemplateException>().having((error) => error.code, 'code', code).having((error) => error.message, 'message', contains(message)));

/// Opens a template, and closes it after the test.
TemplateDocument opened(Object source) {
  final doc = source is Uint8List ? TemplateDocument.fromBytes(source) : TemplateDocument.open(source as String);
  addTearDown(doc.close);
  return doc;
}

void main() {
  test('the library loads and reports its version', () {
    expect(EasyTemplate.version, matches(r'^\d+\.\d+\.\d+'));
    expect(easyTemplateAbiVersion, 1);
    expect(() => EasyTemplate.load('/nowhere/another.so'), throwsTemplate(EasyTemplateStatus.invalidOperation));
    expect(EasyTemplate.load(EasyTemplate.libraryPath), same(EasyTemplate.bindings));
  });

  test('a template is opened from a path or bytes, and its tags are listed', () {
    final path = template('loop - simple.docx');
    for (final source in [path, File(path).readAsBytesSync()]) {
      final tags = opened(source).tags();
      expect(tags.map((tag) => tag['name']), ['loop_prop', 'simple_prop', 'loop_prop']);
      expect(tags.map((tag) => tag['disposition']), ['open', 'selfClosed', 'close']);
    }
  });

  test('text and loops are filled, and the template stays as it was', () {
    final doc = opened(template('loop - simple.docx'));
    final data = {
      'loop_prop': [
        {'simple_prop': 'first ñ €'},
        {'simple_prop': 2},
      ],
    };
    expect(opened(doc.process(data)).text(), 'first ñ €!2!');
    expect(opened(doc.process(jsonEncode(data))).text(), 'first ñ €!2!');
    expect(doc.text(), '{#loop_prop}{simple_prop}!{/loop_prop}');
  });

  test('headers and footers are filled', () {
    final doc = opened(template('header and footer.docx'));
    final filled = opened(doc.process({'my body': 'body', 'my header': 'top', 'my footer': 'bottom'}));
    expect(filled.text('headers'), contains('top'));
    expect(filled.text('footers'), contains('bottom'));
    expect(filled.xml(), startsWith('<w:document'));
    expect(filled.xml('headers'), startsWith('<w:hdr'));
  });

  test('options', () {
    final simple = opened(template('simple.docx'));
    expect(opened(simple.process({}, options: {'skipEmptyTags': true})).text(), '{simple_prop}');
    expect(opened(simple.process(null)).text().trim(), isEmpty);

    final doc = opened(template('custom delimiters.docx'));
    final options = {
      'delimiters': {'tagStart': '{{', 'tagEnd': '}}'},
    };
    final tags = doc.tags(options);
    expect(tags, isNotEmpty);
    expect(tags.map((tag) => tag['rawText']), everyElement(startsWith('{{')));
    final filled = doc.process({for (final tag in tags) tag['name'] as String: 'changed'}, options: options);
    expect(opened(filled).text(), contains('changed'));
  });

  test('images are given as bytes or base64, links as maps', () {
    final doc = opened(template('simple.docx'));
    final panda = File('${fixtures.path}/res/panda1.jpg').readAsBytesSync();
    final sizes = <int>{};
    for (final source in [panda, base64Encode(panda)]) {
      final docx = doc.process({
        'simple_prop': {'_type': 'image', 'source': source, 'format': 'image/jpeg', 'width': 100, 'height': 50},
      });
      expect(opened(docx).xml(), contains('<w:drawing>'));
      sizes.add(docx.length);
    }
    expect(sizes, hasLength(1));

    final linked = doc.process({
      'simple_prop': {'_type': 'link', 'text': 'Home', 'target': 'https://example.com/'},
    });
    expect(opened(linked).xml(), contains('<w:hyperlink'));
  });

  test('a template is filled into a file, and a failure writes nothing', () {
    final folder = Directory.systemTemp.createTempSync('easytemplate-');
    addTearDown(() => folder.deleteSync(recursive: true));
    final doc = opened(template('simple.docx'));
    final path = '${folder.path}/salida ñ.docx';
    doc.processFile(path, {'simple_prop': 'on disk'});
    expect(opened(path).text(), 'on disk');

    final never = '${folder.path}/never.docx';
    expect(() => doc.processFile(never, '{'), throwsTemplate(EasyTemplateStatus.invalidArgument));
    expect(File(never).existsSync(), isFalse);
  });

  test('failures have the status of the library', () {
    expect(() => TemplateDocument.fromBytes(Uint8List.fromList([1, 2, 3])), throwsTemplate(EasyTemplateStatus.invalidFormat));
    expect(() => TemplateDocument.fromBytes(Uint8List(0)), throwsTemplate(EasyTemplateStatus.invalidArgument));
    expect(() => TemplateDocument.open(template('nope.docx')), throwsTemplate(EasyTemplateStatus.io));
    final doc = opened(template('loop - simple.docx'));
    expect(() => doc.process('{ not json'), throwsTemplate(EasyTemplateStatus.invalidArgument));
    expect(() => doc.process(['no']), throwsTemplate(EasyTemplateStatus.invalidArgument));
    expect(() => doc.process({'loop_prop': Object()}), throwsTemplate(EasyTemplateStatus.invalidArgument, 'JSON'));
    expect(() => doc.process({}, options: {'skipEmptyTag': true}), throwsTemplate(EasyTemplateStatus.invalidArgument, 'skipEmptyTag'));
    expect(() => doc.text('nope'), throwsTemplate(EasyTemplateStatus.invalidArgument));
    expect(
        () => doc.process({}, options: {
              'delimiters': {'containerTagClose': '@'},
            }),
        throwsTemplate(EasyTemplateStatus.templateSyntax, 'loop_prop'));
    expect(
        () => doc.process({
              'loop_prop': [
                {
                  'simple_prop': {'_type': 'nope'},
                },
              ],
            }),
        throwsTemplate(EasyTemplateStatus.templateData));
  });

  test('a closed document refuses to work, and closing twice is harmless', () {
    final doc = TemplateDocument.open(template('simple.docx'));
    expect(doc.closed, isFalse);
    doc.close();
    doc.close();
    expect(doc.closed, isTrue);
    expect(doc.tags, throwsTemplate(EasyTemplateStatus.invalidHandle));
  });

  test('a template can be filled in another isolate', () async {
    final path = template('simple.docx');
    final docx = await Isolate.run(() {
      final doc = TemplateDocument.open(path);
      try {
        return doc.process({'simple_prop': 'from an isolate'});
      } finally {
        doc.close();
      }
    });
    expect(opened(docx).text(), 'from an isolate');
  });
}
