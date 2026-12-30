/**
 * API 根地址
 *
 * H5 开发：空字符串，走 Vite 代理到 :5178
 * H5 演示站（Api 同端口 8080 托管）：空字符串，同源
 * 微信小程序：由 config.api.ts 的 API_MODE 决定 debug / release 地址
 */
import { API_MODE, DEBUG_API_BASE, RELEASE_API_BASE } from './config.api'

const DEMO_PUBLIC_BASE = API_MODE === 'release' ? RELEASE_API_BASE : DEBUG_API_BASE

/** 小程序 / 非 H5 使用的后端根地址 */
const MP_API_BASE = DEMO_PUBLIC_BASE

let apiBase = MP_API_BASE

// #ifdef H5
apiBase = ''
// #endif

export const API_BASE = apiBase
export const API_PREFIX = '/api/v1'
export const DEMO_PUBLIC_URL = DEMO_PUBLIC_BASE
export { API_MODE, DEBUG_API_BASE, RELEASE_API_BASE }
