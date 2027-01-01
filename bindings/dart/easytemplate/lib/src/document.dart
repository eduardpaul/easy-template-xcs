import 'dart:convert';
import 'dart:ffi';
import 'dart:typed_data';

import 'package:ffi/ffi.dart';

import 'ffi/bindings.g.dart';
import 'library.dart';

/// A Word document held by the native library: a template, or any other.
///
/// Open one with [open] or [fromBytes], and call [close] when done; a document that is forgotten is released by a
/// native finalizer. A document never changes: [process] returns a new file, so one template can be filled any number
/// of times.
///
/// Calls are synchronous. To keep a Flutter app responsive with very large templates, open and fill the template
/// inside `Isolate.run`.
///
/// `options` are a `Map` (or JSON text) with any of `delimiters` (`tagStart`, `tagEnd`, `containerTagOpen`,
/// `containerTagClose`, `tagOptionsStart`, `tagOptionsEnd`), `skipEmptyTags` (leave tags without data in the document,
/// default false) and `maxXmlDepth` (default 20). A misspelled option is an error.
final class TemplateDocument implements Finalizable {
  TemplateDocument._(this._handle) {
    _finalizer.attach(this, Pointer<Void>.fromAddress(_handle), detach: this);
  }

  static final NativeFinalizer _finalizer = NativeFinalizer(EasyTemplate.bindings.documentCloseFinalizer);

  int _handle;

  EasyTemplateBindings get _native => EasyTemplate.bindings;

  // ---- Opening and closing -----------------------------------------------------------------------------------

  /// Opens a .docx file.
  static TemplateDocument open(String path) {
    final native = EasyTemplate.bindings;
    return using((arena) {
      final handle = arena<IntPtr>();
      _check(native, native.documentOpenFile(_utf8(path, 'path', arena), handle));
      return TemplateDocument._(handle.value);
    });
  }

  /// Opens the bytes of a .docx file (a Flutter asset, for example). They are not kept after the call.
  static TemplateDocument fromBytes(Uint8List bytes) {
    final native = EasyTemplate.bindings;
    return using((arena) {
      final handle = arena<IntPtr>();
      final data = arena<Uint8>(bytes.isEmpty ? 1 : bytes.length);
      data.asTypedList(bytes.length).setAll(0, bytes);
      _check(native, native.documentOpen(data, bytes.length, handle));
      return TemplateDocument._(handle.value);
    });
  }

  /// Whether [close] was called.
  bool get closed => _handle == 0;

  /// Releases the document. Closing it twice does nothing; any other use of a closed document fails.
  void close() {
    if (_handle == 0) return;
    _finalizer.detach(this);
    _native.documentClose(_handle);
    _handle = 0;
  }

  // ---- Reading -----------------------------------------------------------------------------------------------

  /// The tags of the body, the headers and the footers, in order: maps of `name`, `rawText`, `disposition` (`open`,
  /// `close` or `selfClosed`), `placement` (`textNode`, or `attribute` for the alt text of an image) and `options`.
  List<Map<String, dynamic>> tags([Object? options]) {
    final json = _text((arena, out) => _native.documentTags(_open(), _json(options, 'options', arena), out));
    return (jsonDecode(json) as List).cast<Map<String, dynamic>>();
  }

  /// The text of the body (`main`), or of all the `headers` or `footers`, a blank line apart.
  String text([String part = 'main']) => _text((arena, out) => _native.documentText(_open(), _utf8(part, 'part', arena), out));

  /// The XML of the body (`main`), or of the first of `headers` or `footers`; empty when the document has none.
  String xml([String part = 'main']) => _text((arena, out) => _native.documentXml(_open(), _utf8(part, 'part', arena), out));

  // ---- Processing --------------------------------------------------------------------------------------------

  /// Fills the template and returns the new .docx file.
  ///
  /// [data] is a `Map` of tag names and values, or JSON text. Images, links and raw XML are maps with a `_type`; the
  /// `source` of an image is its bytes (a [Uint8List]), or their base64 text:
  ///
  /// ```dart
  /// {
  ///   'name': 'Ana',
  ///   'items': [{'price': 10}],
  ///   'logo': {'_type': 'image', 'source': bytes, 'format': 'image/png', 'width': 100, 'height': 50},
  ///   'site': {'_type': 'link', 'text': 'Home', 'target': 'https://example.com'},
  /// }
  /// ```
  Uint8List process(Object? data, {Object? options}) {
    final native = _native;
    return using((arena) {
      final bytes = arena<Pointer<Uint8>>();
      final length = arena<Size>();
      _check(native, native.documentProcess(_open(), _json(data, 'data', arena), _json(options, 'options', arena), bytes, length));
      try {
        return Uint8List.fromList(bytes.value.asTypedList(length.value));
      } finally {
        native.free(bytes.value.cast());
      }
    });
  }

  /// [process] into a file. Nothing is written when processing fails.
  void processFile(String path, Object? data, {Object? options}) {
    final native = _native;
    using((arena) => _check(
        native,
        native.documentProcessFile(
            _open(), _json(data, 'data', arena), _json(options, 'options', arena), _utf8(path, 'path', arena))));
  }

  // ---- Helpers -----------------------------------------------------------------------------------------------

  int _open() {
    if (_handle == 0) {
      throw TemplateException('The document is closed.', EasyTemplateStatus.invalidHandle);
    }
    return _handle;
  }

  /// Makes a call that hands out a string; copies it and releases it.
  String _text(int Function(Arena arena, Pointer<Pointer<Utf8>> out) call) {
    final native = _native;
    return using((arena) {
      final out = arena<Pointer<Utf8>>();
      _check(native, call(arena, out));
      try {
        return out.value.toDartString();
      } finally {
        native.free(out.value.cast());
      }
    });
  }
}

/// Throws the [TemplateException] of a failed call.
void _check(EasyTemplateBindings native, int status) {
  if (status == EasyTemplateStatus.ok) return;
  final message = native.lastErrorMessage();
  throw TemplateException(message == nullptr ? 'The call failed with status $status.' : message.toDartString(), status);
}

/// Text as UTF-8 in [arena]. A NUL would end it early, so it is refused.
Pointer<Utf8> _utf8(String value, String name, Arena arena) {
  if (value.contains('\x00')) {
    throw TemplateException('$name must not contain NUL characters.', EasyTemplateStatus.invalidArgument);
  }
  return value.toNativeUtf8(allocator: arena);
}

/// A JSON argument: a `Map` is encoded (bytes as base64), text is passed as it is, null is "not given".
Pointer<Utf8> _json(Object? value, String name, Arena arena) {
  switch (value) {
    case null:
      return nullptr;
    case String text:
      return _utf8(text, name, arena);
    case Map():
      try {
        return _utf8(jsonEncode(_withBase64(value)), name, arena);
      } on JsonUnsupportedObjectError catch (error) {
        throw TemplateException('$name cannot be written as JSON: $error', EasyTemplateStatus.invalidArgument);
      }
    default:
      throw TemplateException('$name must be a Map or JSON text.', EasyTemplateStatus.invalidArgument);
  }
}

/// The value with every [Uint8List] as base64 text. (A list of numbers to jsonEncode, so its toEncodable never sees it.)
Object? _withBase64(Object? value) => switch (value) {
      Uint8List bytes => base64Encode(bytes),
      Map map => {for (final MapEntry(:key, :value) in map.entries) key: _withBase64(value)},
      List list => [for (final item in list) _withBase64(item)],
      _ => value,
    };
