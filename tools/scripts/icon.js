// Draws the app icon from Assets/app.svg: npm ci --ignore-scripts && node icon.js; writes app.ico and docs/media/icon.png.
const fs = require("fs"), path = require("path");
const { Resvg } = require("@resvg/resvg-js");

const root = path.join(__dirname, "..", "..");
const source = path.join(root, "src", "LangBlink", "Assets", "app.svg");
const icoFile = path.join(root, "src", "LangBlink", "Assets", "app.ico");
const readmeFile = path.join(root, "docs", "media", "icon.png");
const IcoSizes = [256, 64, 48, 40, 32, 24, 20, 16];
// The README shows it at 32 pixels, so that it stays sharp on high-DPI screens.
const ReadmeSize = 64;
// The drawing of the SVG for a size, where it is not the large one: made for that size, or for half of it.
const Drawings = { 16: "icon-16", 20: "icon-20", 24: "icon-24", 32: "icon-32", 40: "icon-20" };
const Large = "icon-256";

const svg = fs.readFileSync(source, "utf8");

function draw(size) {
  const shown = `<use href="#${Large}"`, drawing = Drawings[size] || Large;
  if (!svg.includes(shown) || !svg.includes(`id="${drawing}"`)) throw new Error(`app.svg has no ${shown} or no ${drawing}`);
  const image = new Resvg(svg.replace(shown, `<use href="#${drawing}"`), { fitTo: { mode: "width", value: size } }).render();
  if (image.width !== size || image.height !== size) throw new Error(`drawn ${image.width}x${image.height}, not ${size}`);
  return image.asPng();
}

// An icon file of PNG images: a header, an entry of 16 bytes per image, the images. A side of 256 is written as 0.
function ico(sizes) {
  const images = sizes.map(draw), head = Buffer.alloc(6 + 16 * sizes.length);
  head.writeUInt16LE(1, 2);
  head.writeUInt16LE(sizes.length, 4);
  let offset = head.length;
  sizes.forEach((size, i) => {
    const at = 6 + 16 * i;
    head[at] = head[at + 1] = size % 256;
    head.writeUInt16LE(1, at + 4);
    head.writeUInt16LE(32, at + 6);
    head.writeUInt32LE(images[i].length, at + 8);
    head.writeUInt32LE(offset, at + 12);
    offset += images[i].length;
  });
  return Buffer.concat([head, ...images]);
}

try {
  for (const [file, bytes] of [[icoFile, ico(IcoSizes)], [readmeFile, draw(ReadmeSize)]]) {
    fs.writeFileSync(file, bytes);
    console.log(`${path.relative(root, file)} ${bytes.length} bytes`);
  }
} catch (e) {
  console.error(e.message);
  process.exit(1);
}
