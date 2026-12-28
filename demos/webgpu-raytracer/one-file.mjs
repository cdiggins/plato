// Puts the built page and its script into one file that opens without a server: dist/plato-ray-tracer.html.
import { readFileSync, writeFileSync } from 'node:fs';

const path = p => new URL(p, import.meta.url);
const tag = '<script type="module" src="dist/main.js"></script>';
const page = readFileSync(path('index.html'), 'utf8');
const script = readFileSync(path('dist/main.js'), 'utf8');
if (!page.includes(tag) || script.includes('</script')) throw new Error('The page or its script is not as expected.');
writeFileSync(path('dist/plato-ray-tracer.html'), page.replace(tag, () => `<script type="module">${script}</script>`));
