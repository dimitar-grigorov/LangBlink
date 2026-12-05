// Regenerates the flags from the pinned flag-icons version (package.json here; MIT, see docs/THIRD-PARTY-NOTICES.txt):
//   cd tools/scripts && npm ci --ignore-scripts && node flags.js
// Each two-letter 4x3 SVG is drawn at 96x72 and written to src/LangBlink/Assets/Flags/<code>.png, to look at and to see what a new
// version changed, and all of them are packed into src/LangBlink/Assets/flags.bin, which the exe carries.
// The only network use is that npm ci, from registry.npmjs.org; node_modules stays out of git.
//
// flags.bin, numbers little-endian:
//   u16 count, u8 width, u8 height
//   count times, sorted by code: two capital letters, u32 offset of the flag from the start of the file
//   per flag: u8 colors - 1, the colors as premultiplied BGRA, then the pixels row after row as color numbers
//   in runs: a byte n below 128 is followed by n + 1 color numbers, a byte n from 128 by one that repeats n - 126 times
const fs = require("fs"), path = require("path"), zlib = require("zlib");
const { Resvg } = require("@resvg/resvg-js");

const root = path.join(__dirname, "..", "..");
const source = path.join(__dirname, "node_modules", "flag-icons", "flags", "4x3");
const pngFolder = path.join(root, "src", "LangBlink", "Assets", "Flags");
const pack = path.join(root, "src", "LangBlink", "Assets", "flags.bin");
const W = 96, H = 72, MaxColors = 256;

// Premultiplied RGBA. Where shapes meet, or end short of the edge, the drawing leaves pixels a little transparent:
// those are made opaque. Only a flag that is not a rectangle (Nepal's) has clear pixels, and keeps its alpha.
function draw(svg) {
  const image = new Resvg(svg, { fitTo: { mode: "width", value: W } }).render();
  if (image.width !== W || image.height !== H) throw new Error(`drawn ${image.width}x${image.height}`);
  const px = Buffer.from(image.pixels);
  let clear = false;
  for (let i = 3; i < px.length; i += 4) clear ||= px[i] === 0;
  if (!clear)
    for (let i = 0; i < px.length; i += 4) {
      for (let c = 0; c < 3; c++) px[i + c] = Math.min(255, Math.round(px[i + c] * 255 / px[i + 3]));
      px[i + 3] = 255;
    }
  return px;
}

function chunk(type, data) {
  const body = Buffer.concat([Buffer.from(type, "latin1"), data]), out = Buffer.alloc(body.length + 8);
  out.writeUInt32BE(data.length, 0);
  body.copy(out, 4);
  out.writeUInt32BE(zlib.crc32(body), body.length + 4);
  return out;
}

// The smallest of: a palette at 1, 2, 4 or 8 bits where the colors fit, and RGB or RGBA with each row filter.
function png(px) {
  const straight = Buffer.from(px);
  let opaque = true;
  for (let i = 0; i < px.length; i += 4) {
    const a = px[i + 3];
    opaque &&= a === 255;
    for (let c = 0; c < 3; c++) straight[i + c] = a === 0 ? 0 : Math.min(255, Math.round(px[i + c] * 255 / a));
  }
  const header = (depth, type) => {
    const h = Buffer.alloc(13);
    h.writeUInt32BE(W, 0);
    h.writeUInt32BE(H, 4);
    h[8] = depth;
    h[9] = type;
    return chunk("IHDR", h);
  };
  const file = (...chunks) => Buffer.concat([Buffer.from("\x89PNG\r\n\x1a\n", "latin1"), ...chunks, chunk("IEND", Buffer.alloc(0))]);
  const deflate = raw => chunk("IDAT", zlib.deflateSync(raw, { level: 9 }));
  const tries = [];

  const bytes = opaque ? 3 : 4, row = 1 + W * bytes;
  for (let filter = 0; filter <= 2; filter++) {
    const raw = Buffer.alloc(H * row);
    for (let y = 0; y < H; y++) {
      raw[y * row] = filter;
      for (let x = 0; x < W; x++)
        for (let c = 0; c < bytes; c++) {
          const at = (xx, yy) => xx < 0 || yy < 0 ? 0 : straight[(yy * W + xx) * 4 + c];
          raw[y * row + 1 + x * bytes + c] = at(x, y) - (filter === 1 ? at(x - 1, y) : filter === 2 ? at(x, y - 1) : 0);
        }
    }
    tries.push(file(header(8, opaque ? 2 : 6), deflate(raw)));
  }

  const colors = new Map();
  for (let i = 0; i < px.length; i += 4) {
    const color = straight.readUInt32LE(i);
    if (!colors.has(color)) colors.set(color, colors.size);
  }
  if (colors.size <= 256) {
    const depth = colors.size <= 2 ? 1 : colors.size <= 4 ? 2 : colors.size <= 16 ? 4 : 8, rowBytes = 1 + W * depth / 8;
    const raw = Buffer.alloc(H * rowBytes), plte = Buffer.alloc(colors.size * 3), trns = Buffer.alloc(colors.size);
    for (const [color, n] of colors) {
      plte.writeUIntLE(color & 0xFFFFFF, n * 3, 3);
      trns[n] = color >>> 24;
    }
    for (let y = 0; y < H; y++)
      for (let x = 0; x < W; x++)
        raw[y * rowBytes + 1 + (x * depth >> 3)] |= colors.get(straight.readUInt32LE((y * W + x) * 4)) << (8 - depth - x * depth % 8);
    tries.push(file(header(depth, 3), chunk("PLTE", plte), ...(opaque ? [] : [chunk("tRNS", trns)]), deflate(raw)));
  }
  return tries.reduce((a, b) => b.length < a.length ? b : a);
}

// The colors as premultiplied BGRA numbers and each pixel's color number. Past MaxColors, which only the shades
// along the edges of an emblem reach, the most used half stays, then the color farthest from every color kept so far
// is added until the palette is full; each of the rest becomes the nearest kept one.
function palette(px) {
  const used = new Map();
  const bgra = i => (px[i + 3] << 24 | px[i] << 16 | px[i + 1] << 8 | px[i + 2]) >>> 0;
  for (let i = 0; i < px.length; i += 4) used.set(bgra(i), (used.get(bgra(i)) || 0) + 1);
  const all = [...used.keys()].sort((a, b) => used.get(b) - used.get(a) || a - b);
  const distance = (a, b) => [0, 8, 16, 24].reduce((sum, s) => sum + ((a >>> s & 255) - (b >>> s & 255)) ** 2, 0);
  const colors = all.slice(0, all.length > MaxColors ? MaxColors / 2 : MaxColors);
  const rest = all.slice(colors.length), nearest = rest.map(c => colors.reduce((n, k, i) => distance(c, k) < distance(c, colors[n]) ? i : n, 0));
  while (rest.length && colors.length < MaxColors) {
    let far = 0;
    rest.forEach((c, i) => { if (distance(c, colors[nearest[i]]) > distance(rest[far], colors[nearest[far]])) far = i; });
    colors.push(rest[far]);
    rest.forEach((c, i) => { if (distance(c, rest[far]) < distance(c, colors[nearest[i]])) nearest[i] = colors.length - 1; });
  }
  const number = new Map(colors.map((c, n) => [c, n]));
  rest.forEach((c, i) => { if (!number.has(c)) number.set(c, nearest[i]); });
  const pixels = Buffer.alloc(W * H);
  for (let i = 0; i < W * H; i++) pixels[i] = number.get(bgra(i * 4));
  return { colors, pixels };
}

function runs(pixels) {
  const out = [];
  for (let i = 0; i < pixels.length;) {
    let same = 1;
    while (same < 129 && i + same < pixels.length && pixels[i + same] === pixels[i]) same++;
    if (same > 1) {
      out.push(126 + same, pixels[i]);
      i += same;
      continue;
    }
    // literals up to the next three equal pixels: a run of two inside them would cost a byte more than it saves
    let end = i + 1;
    while (end < pixels.length && end - i < 128 && !(end + 2 < pixels.length && pixels[end] === pixels[end + 1] && pixels[end] === pixels[end + 2])) end++;
    out.push(end - i - 1, ...pixels.subarray(i, end));
    i = end;
  }
  return Buffer.from(out);
}

function packed(px) {
  const { colors, pixels } = palette(px), head = Buffer.alloc(1 + colors.length * 4);
  head[0] = colors.length - 1;
  colors.forEach((color, n) => head.writeUInt32LE(color, 1 + n * 4));
  return Buffer.concat([head, runs(pixels)]);
}

function main() {
  if (!fs.existsSync(source)) throw new Error("no tools\\node_modules\\flag-icons: run npm ci --ignore-scripts in tools first");
  // xx is flag-icons' picture for an unknown country; LangBlink shows the code there
  const codes = fs.readdirSync(source).map(f => /^([a-z]{2})\.svg$/.exec(f)).filter(m => m && m[1] !== "xx").map(m => m[1]).sort();
  fs.rmSync(pngFolder, { recursive: true, force: true });
  fs.mkdirSync(pngFolder, { recursive: true });
  fs.mkdirSync(path.dirname(pack), { recursive: true });

  const index = Buffer.alloc(4 + codes.length * 6), flags = [];
  index.writeUInt16LE(codes.length, 0);
  index[2] = W;
  index[3] = H;
  let offset = index.length, pngBytes = 0;
  codes.forEach((code, n) => {
    const px = draw(fs.readFileSync(path.join(source, code + ".svg")));
    const image = png(px), flag = packed(px);
    fs.writeFileSync(path.join(pngFolder, code + ".png"), image);
    pngBytes += image.length;
    index.write(code.toUpperCase(), 4 + n * 6, "latin1");
    index.writeUInt32LE(offset, 4 + n * 6 + 2);
    flags.push(flag);
    offset += flag.length;
  });
  fs.writeFileSync(pack, Buffer.concat([index, ...flags]));
  const version = require("flag-icons/package.json").version;
  console.log(`flag-icons ${version}: ${codes.length} flags, Assets\\Flags ${pngBytes} bytes, flags.bin ${offset} bytes`);
}

try {
  main();
} catch (e) {
  console.error(e.message);
  process.exit(1);
}
