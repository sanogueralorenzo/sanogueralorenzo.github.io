import { mkdirSync, writeFileSync } from 'node:fs'
import { brotliCompressSync } from 'node:zlib'
import { build } from 'esbuild'

const { outputFiles } = await build({
  entryPoints: ['app.ts', 'app.css', 'conversation/highlight.ts'],
  entryNames: '[name]',
  bundle: true,
  minify: true,
  target: 'es2022',
  format: 'esm',
  external: ['./highlight.js'],
  legalComments: 'inline',
  outdir: 'dist',
  write: false,
})

mkdirSync('dist', { recursive: true })
for (const { path, contents } of outputFiles) {
  writeFileSync(path, contents)
  writeFileSync(path + '.br', brotliCompressSync(contents))
}
