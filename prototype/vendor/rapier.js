// Shim de chargement : le vrai module Rapier (WASM inline, ~2 Mo) est stocké en parties base64
// (limite de taille des outils de push GitHub) et reconstitué à l'exécution.
const PARTS = ["parts/rapier.b64.00.txt", "parts/rapier.b64.01.txt", "parts/rapier.b64.02.txt", "parts/rapier.b64.03.txt", "parts/rapier.b64.04.txt", "parts/rapier.b64.05.txt", "parts/rapier.b64.06.txt", "parts/rapier.b64.07.txt", "parts/rapier.b64.08.txt", "parts/rapier.b64.09.txt"];
let s = '';
for (const p of PARTS) s += await (await fetch(new URL(p, import.meta.url))).text();
const bin = Uint8Array.from(atob(s), (c) => c.charCodeAt(0));
const m = await import(URL.createObjectURL(new Blob([bin], { type: 'text/javascript' })));
export default m.default ?? m;
