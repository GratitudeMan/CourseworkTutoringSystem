/**
 * 微信代码质量：确保 app.json 含 lazyCodeLoading，project.config 含基础库版本。
 * 用法：node scripts/patch-mp-weixin.mjs [dist/build/mp-weixin]
 */
import fs from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'

const __dirname = path.dirname(fileURLToPath(import.meta.url))
const outDir = path.resolve(__dirname, '..', process.argv[2] || 'dist/build/mp-weixin')
const appJsonPath = path.join(outDir, 'app.json')
const projectConfigPath = path.join(outDir, 'project.config.json')

if (!fs.existsSync(appJsonPath)) {
  console.error('[patch-mp-weixin] 找不到', appJsonPath)
  process.exit(1)
}

const app = JSON.parse(fs.readFileSync(appJsonPath, 'utf8'))
if (app.lazyCodeLoading !== 'requiredComponents') {
  app.lazyCodeLoading = 'requiredComponents'
  fs.writeFileSync(appJsonPath, JSON.stringify(app, null, 2) + '\n', 'utf8')
  console.log('[patch-mp-weixin] 已写入 app.json lazyCodeLoading=requiredComponents')
} else {
  console.log('[patch-mp-weixin] app.json 已含 lazyCodeLoading')
}

if (fs.existsSync(projectConfigPath)) {
  const proj = JSON.parse(fs.readFileSync(projectConfigPath, 'utf8'))
  if (!proj.libVersion || proj.libVersion < '2.11.1') {
    proj.libVersion = '3.5.5'
    fs.writeFileSync(projectConfigPath, JSON.stringify(proj, null, 2) + '\n', 'utf8')
    console.log('[patch-mp-weixin] 已设置 project.config libVersion=3.5.5')
  }
}

console.log('[patch-mp-weixin] 完成 →', outDir)
