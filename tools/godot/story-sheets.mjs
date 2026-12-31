import { createHash } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import assert from 'node:assert/strict';

// Palette-reduced v5.5 sheets (dd9f9354), same 16px UV grid as ArMM1998's originals.
export function verifySheets(target) {
  for (const [file, digest] of [
    ['Overworld.png', 'b5d3842b1ad77423e8d22e9c7953346dff7002471059aa622c09212abbfbd36d'],
    ['objects.png', '2ce5aacec82a2366266511af72466a22462d97a18622d1b7a0ff3c89e5c0e0d5'],
  ]) assert.equal(createHash('sha256').update(readFileSync(join(target, file))).digest('hex'), digest, file);
}
