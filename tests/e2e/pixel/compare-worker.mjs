// Worker of compare.mjs: decodes one PNG pair, compares every RGBA byte (no threshold, no anti-alias tolerance) and, when they differ, writes the
// three-panel diff image (baseline | current | magenta on a dimmed baseline).
import fs from 'node:fs'
import path from 'node:path'
import { parentPort } from 'node:worker_threads'
import { PNG } from 'pngjs'

parentPort.on('message', (job) => {
  try {
    parentPort.postMessage({ id: job.id, ...compareOne(job) })
  } catch (e) {
    parentPort.postMessage({ id: job.id, error: String(e?.message ?? e) })
  }
})

function compareOne({ base, cur, diffFile }) {
  const a = PNG.sync.read(fs.readFileSync(base))
  const b = PNG.sync.read(fs.readFileSync(cur))
  const sameSize = a.width === b.width && a.height === b.height
  const w = Math.max(a.width, b.width)
  const h = Math.max(a.height, b.height)
  let count = 0
  let minX = Infinity, minY = Infinity, maxX = -1, maxY = -1
  const differs = new Uint8Array(w * h)
  for (let y = 0; y < h; y++) {
    for (let x = 0; x < w; x++) {
      const inA = x < a.width && y < a.height
      const inB = x < b.width && y < b.height
      let diff = inA !== inB
      if (inA && inB) {
        const ia = (y * a.width + x) * 4
        const ib = (y * b.width + x) * 4
        diff = a.data[ia] !== b.data[ib] || a.data[ia + 1] !== b.data[ib + 1] || a.data[ia + 2] !== b.data[ib + 2] || a.data[ia + 3] !== b.data[ib + 3]
      }
      if (diff) {
        differs[y * w + x] = 1
        count++
        if (x < minX) minX = x
        if (y < minY) minY = y
        if (x > maxX) maxX = x
        if (y > maxY) maxY = y
      }
    }
  }
  const result = { pixels: count, sameSize, base: [a.width, a.height], cur: [b.width, b.height], bbox: count ? [minX, minY, maxX - minX + 1, maxY - minY + 1] : null }
  if (count === 0) return result

  // three panels side by side, 8 px grey gap; areas outside a smaller image are a grey checkerboard
  const gap = 8
  const out = new PNG({ width: w * 3 + gap * 2, height: h })
  const put = (ox, x, y, r, g, bl) => { const i = (y * out.width + ox + x) * 4; out.data[i] = r; out.data[i + 1] = g; out.data[i + 2] = bl; out.data[i + 3] = 255 }
  for (let y = 0; y < h; y++) {
    for (let x = 0; x < out.width; x++) put(0, x, y, 128, 128, 128)
    for (let x = 0; x < w; x++) {
      const checker = ((x >> 3) + (y >> 3)) % 2 ? 200 : 230
      for (const [img, ox] of [[a, 0], [b, w + gap]]) {
        if (x < img.width && y < img.height) {
          const i = (y * img.width + x) * 4
          const al = img.data[i + 3] / 255
          put(ox, x, y, Math.round(img.data[i] * al + 255 * (1 - al)), Math.round(img.data[i + 1] * al + 255 * (1 - al)), Math.round(img.data[i + 2] * al + 255 * (1 - al)))
        } else put(ox, x, y, checker, checker, checker)
      }
      const ox = 2 * (w + gap)
      if (differs[y * w + x]) put(ox, x, y, 255, 0, 255)
      else if (x < a.width && y < a.height) {
        const i = (y * a.width + x) * 4
        const grey = Math.round((a.data[i] * 0.299 + a.data[i + 1] * 0.587 + a.data[i + 2] * 0.114) * 0.35 + 255 * 0.65)
        put(ox, x, y, grey, grey, grey)
      } else put(ox, x, y, checker, checker, checker)
    }
  }
  fs.mkdirSync(path.dirname(diffFile), { recursive: true })
  fs.writeFileSync(diffFile, PNG.sync.write(out))
  return result
}
