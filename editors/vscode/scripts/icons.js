// Makes the icon font of the extension (media/icons/soro.woff) from the drawings in icons/: one glyph each, from U+E001,
// in the order of their file names. Run it (npm run icons) after a drawing is added or changed; the font is kept in the repository.
// A drawing is 16 by 16, of filled shapes only (a font has no strokes): a line is drawn as the outline of its width.
// The buttons of the extension are in this font, and not pictures, so that VS Code gives them the color of its own icons.
const fs = require('fs'), path = require('path');
const SVGIcons2SVGFontStream = require('svgicons2svgfont');
const svg2ttf = require('svg2ttf'), ttf2woff = require('ttf2woff');

const stream = new SVGIcons2SVGFontStream({ fontName: 'soro', normalize: true, fontHeight: 1000, log() {} });
let font = '';
stream.on('data', part => { font += part; }).on('end', () => {
    const ttf = Buffer.from(svg2ttf(font, {}).buffer);
    fs.writeFileSync(path.join(__dirname, '..', 'media', 'icons', 'soro.woff'), Buffer.from(ttf2woff(new Uint8Array(ttf)).buffer));
    console.log('wrote soro.woff');
});
fs.readdirSync(path.join(__dirname, '..', 'icons')).filter(f => f.endsWith('.svg')).sort().forEach((file, i) => {
    const glyph = fs.createReadStream(path.join(__dirname, '..', 'icons', file));
    glyph.metadata = { unicode: [String.fromCharCode(0xE001 + i)], name: path.basename(file, '.svg') };
    stream.write(glyph);
    console.log(path.basename(file, '.svg'), (0xE001 + i).toString(16));
});
stream.end();