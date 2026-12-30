/**
 * 小程序 API 地址模式（发布必改文件）
 *
 * - debug：本地/真机调试 → DEBUG_API_BASE（电脑局域网 IP + 开发端口 5178）
 * - release：上传体验版/正式包 → RELEASE_API_BASE（公网 HTTPS 域名，穿透到演示 8080）
 *
 * 请用 npm 脚本切换，勿手改漏改：
 *   npm run mp:use-debug
 *   npm run mp:use-release
 *   npm run build:mp-weixin:release   （自动切 release 构建后再切回 debug）
 *
 * 详见：docs/RELEASE_CHECKLIST.md
 */
export type ApiMode = 'debug' | 'release'

/** 当前模式：debug | release —— 由 scripts/set-mp-api-mode.mjs 维护 */
export const API_MODE: ApiMode = 'debug'

/** 调试地址：真机调试用电脑当前局域网 IP:5178（开发者工具模拟器也可用） */
export const DEBUG_API_BASE = 'http://192.0.2.10:5178'

/** 正式/体验版地址：内网穿透域名 → 本机演示部署 8080 */
export const RELEASE_API_BASE = 'https://api.example.com'
