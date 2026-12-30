/**
 * 切换小程序 API 模式：debug | release
 * 用法：node scripts/set-mp-api-mode.mjs debug
 *       node scripts/set-mp-api-mode.mjs release
 */
import fs from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'

const mode = String(process.argv[2] || '').trim().toLowerCase()
if (mode !== 'debug' && mode !== 'release') {
  console.error('用法: node scripts/set-mp-api-mode.mjs <debug|release>')
  process.exit(1)
}

const __dirname = path.dirname(fileURLToPath(import.meta.url))
const file = path.join(__dirname, '../src/config.api.ts')
let text = fs.readFileSync(file, 'utf8')

if (!/export const API_MODE:\s*ApiMode\s*=\s*'(debug|release)'/.test(text)) {
  console.error('无法在 config.api.ts 中定位 API_MODE，请检查文件格式')
  process.exit(1)
}

text = text.replace(
  /export const API_MODE:\s*ApiMode\s*=\s*'(debug|release)'/,
  `export const API_MODE: ApiMode = '${mode}'`,
)
fs.writeFileSync(file, text, 'utf8')

const baseHint =
  mode === 'release'
    ? 'RELEASE_API_BASE（正式域名，如 https://api.example.com）'
    : 'DEBUG_API_BASE（局域网 IP:5178）'
console.log(`[set-mp-api-mode] API_MODE = ${mode} → 小程序将使用 ${baseHint}`)
console.log(`[set-mp-api-mode] 已写入 ${file}`)
