// Makes the icon font of the extension (media/icons/soro-HASH.woff) from the drawings in icons/: one glyph each, from U+E001,
// in the order of their file names, and writes its name into package.json. Run it (npm run icons) after a drawing is added
// or changed; the font is kept in the repository.
// A drawing is 16 by 16, of filled shapes only (a font has no strokes): a line is drawn as the outline of its width.
// The buttons of the extension are in this font, and not pictures, so that VS Code gives them the color of its own icons.
const fs = require('fs'), path = require('path');
const SVGIcons2SVGFontStream = require('svgicons2svgfont');
const svg2ttf = require('svg2ttf'), ttf2woff = require('ttf2woff');

const stream = new SVGIcons2SVGFontStream({ fontName: 'soro', normalize: true, fontHeight: 1000, log() {} });
let font = '';
stream.on('data', part => { font += part; }).on('end', () => {
    const ttf = Buffer.from(svg2ttf(font, { ts: 0 }).buffer);
    // The file is named after what is drawn in it: VS Code keeps a font it has loaded under its path, and would go on
    // showing the one before (a blank where a drawing was added) until it is started again.
    const name = `soro-${require('crypto').createHash('sha1').update(font).digest('hex').slice(0, 8)}.woff`;
    const dir = path.join(__dirname, '..', 'media', 'icons');
    fs.readdirSync(dir).filter(f => /^soro.*\.woff$/.test(f)).forEach(f => fs.unlinkSync(path.join(dir, f)));
    fs.writeFileSync(path.join(dir, name), Buffer.from(ttf2woff(new Uint8Array(ttf)).buffer));
    const manifest = path.join(__dirname, '..', 'package.json');
    fs.writeFileSync(manifest, fs.readFileSync(manifest, 'utf8').replace(/media\/icons\/soro[^"]*\.woff/g, `media/icons/${name}`));
    console.log(`wrote ${name}`);
});
fs.readdirSync(path.join(__dirname, '..', 'icons')).filter(f => f.endsWith('.svg')).sort().forEach((file, i) => {
    const glyph = fs.createReadStream(path.join(__dirname, '..', 'icons', file));
    glyph.metadata = { unicode: [String.fromCharCode(0xE001 + i)], name: path.basename(file, '.svg') };
    stream.write(glyph);
    console.log(path.basename(file, '.svg'), (0xE001 + i).toString(16));
});
stream.end();