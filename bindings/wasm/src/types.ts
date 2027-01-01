// The JSON shapes the library accepts and returns. @easytemplate/node and @easytemplate/wasm each have this file;
// tests/Easy.Template.XCS.Abi.Tests fails when their declarations differ.

/** The marks that make a tag. Every one may be left out; the defaults are those of `{#name [option: 1]}`. */
export interface Delimiters {
  /** Default: `{`. */
  tagStart?: string;
  /** Default: `}`. */
  tagEnd?: string;
  /** What opens a loop or condition. Default: `#`. */
  containerTagOpen?: string;
  /** What closes a loop or condition. Default: `/`. */
  containerTagClose?: string;
  /** Default: `[`. */
  tagOptionsStart?: string;
  /** Default: `]`. */
  tagOptionsEnd?: string;
}

/** How a template is read. A misspelled option is an error, not ignored. */
export interface TemplateOptions {
  delimiters?: Delimiters;
  /** Leave tags without data in the document instead of removing them. Default: false. */
  skipEmptyTags?: boolean;
  /** How deep the XML of a document may nest. Default: 20. */
  maxXmlDepth?: number;
}

/** A part of a document: the body, all the headers, or all the footers. */
export type DocumentPart = 'main' | 'headers' | 'footers';

/** A tag found in a template. */
export interface TemplateTag {
  name: string;
  /** The tag as it is written in the document, delimiters included. */
  rawText: string;
  disposition: 'open' | 'close' | 'selfClosed';
  /** In the text, or in an attribute (the alt text of a placeholder image). */
  placement: 'textNode' | 'attribute';
  /** What the tag says between `[` and `]`, or null. */
  options: Record<string, unknown> | null;
}

/** Replaces a tag, or the placeholder image whose alt text is the tag, with an image. */
export interface ImageContent {
  _type: 'image';
  /** The bytes of the image, or their base64 text. */
  source: Uint8Array | ArrayBuffer | string;
  /** The media type: `image/png`, `image/jpeg`, `image/gif`, `image/bmp` or `image/svg+xml`. */
  format: string;
  /** In pixels. Required, except for a placeholder image, which keeps its size when this is left out. */
  width?: number;
  /** In pixels; see width. */
  height?: number;
  altText?: string;
  /** From 0 (opaque) to 100. Default: opaque, or what the placeholder image has. */
  transparencyPercent?: number;
}

/** Replaces a tag with a hyperlink. */
export interface LinkContent {
  _type: 'link';
  /** What the document shows; the target when it is left out. */
  text?: string;
  target: string;
  tooltip?: string;
}

/** Replaces a tag with WordprocessingML. */
export interface RawXmlContent {
  _type: 'rawXml';
  xml: string | string[];
  /** Replace the whole paragraph of the tag, not only its text. Default: false. */
  replaceParagraph?: boolean;
}

/** What a tag can be given: text, a list for a loop, a condition, an object with more tags, or a content object. */
export type TemplateValue =
  | string
  | number
  | boolean
  | null
  | undefined
  | ImageContent
  | LinkContent
  | RawXmlContent
  | TemplateData
  | readonly TemplateValue[];

/** The data of a template: tag names and their values. */
export interface TemplateData {
  [tag: string]: TemplateValue;
}
