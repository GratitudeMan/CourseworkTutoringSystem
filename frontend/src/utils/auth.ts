import { devLogin, refreshLogin } from '@/api/auth'
import type { LoginResponse } from '@/utils/authTypes'
import { clearImageCache } from '@/utils/imageCache'
import { setLocalProfileReady } from '@/utils/studentProfile'

const TOKEN_KEY = 'access_token'
const EXPIRES_KEY = 'access_token_expires_at'
const LOGIN_METHOD_KEY = 'login_method'

export type LoginMethod = 'wechat' | 'phone' | 'password' | 'email' | 'dev' | ''

export function getAccessToken(): string {
  try {
    return String(uni.getStorageSync(TOKEN_KEY) || '')
  } catch {
    return ''
  }
}

export function clearAccessToken() {
  try {
    uni.removeStorageSync(TOKEN_KEY)
    uni.removeStorageSync(EXPIRES_KEY)
    uni.removeStorageSync(LOGIN_METHOD_KEY)
    uni.removeStorageSync('auth_user')
  } catch {
    // ignore
  }
}

export function setLoginMethod(method: LoginMethod) {
  try {
    if (method) uni.setStorageSync(LOGIN_METHOD_KEY, method)
    else uni.removeStorageSync(LOGIN_METHOD_KEY)
  } catch {
    // ignore
  }
}

export function getLoginMethod(): LoginMethod {
  try {
    return String(uni.getStorageSync(LOGIN_METHOD_KEY) || '') as LoginMethod
  } catch {
    return ''
  }
}

export function loginMethodLabel(method?: LoginMethod): string {
  switch (method || getLoginMethod()) {
    case 'wechat':
      return '微信登录'
    case 'phone':
      return '手机号登录'
    case 'email':
      return '邮箱登录'
    case 'password':
      return '账号密码登录'
    case 'dev':
      return '开发登录'
    default:
      return '已登录'
  }
}

/** 退出 / 切换账号：清票与本地档案标记，并进入登录页 */
export function logoutToLogin() {
  clearAccessToken()
  setLocalProfileReady(false)
  try {
    clearImageCache()
  } catch {
    /* ignore */
  }
  uni.reLaunch({ url: '/pages/login/index?from=logout' })
}

export function setAccessToken(token: string, expiresInSeconds?: number) {
  uni.setStorageSync(TOKEN_KEY, token)
  if (expiresInSeconds && expiresInSeconds > 0) {
    uni.setStorageSync(EXPIRES_KEY, Date.now() + expiresInSeconds * 1000)
  }
}

export function applyLogin(res: LoginResponse) {
  setAccessToken(res.token, res.expiresIn)
  try {
    uni.setStorageSync('auth_user', JSON.stringify(res.user ?? {}))
  } catch {
    // ignore
  }
  return res.token
}

export function getStoredAuthUser(): LoginResponse['user'] | null {
  try {
    const raw = uni.getStorageSync('auth_user')
    if (!raw) return null
    return typeof raw === 'string' ? JSON.parse(raw) : raw
  } catch {
    return null
  }
}

export function setStoredAuthUser(user: LoginResponse['user'] | null) {
  try {
    if (!user) uni.removeStorageSync('auth_user')
    else uni.setStorageSync('auth_user', JSON.stringify(user))
  } catch {
    // ignore
  }
}

export function isTokenExpired(): boolean {
  try {
    const exp = Number(uni.getStorageSync(EXPIRES_KEY) || 0)
    if (!exp) return false
    return Date.now() > exp - 60_000
  } catch {
    return false
  }
}

export function hasValidToken(): boolean {
  const t = getAccessToken()
  return !!t && !isTokenExpired()
}

/** 有票则返回；force 时走 refresh；无票抛错（由页面跳转登录） */
export async function ensureLogin(force = false): Promise<string> {
  const existing = getAccessToken()
  if (!force && existing && !isTokenExpired()) return existing

  if (force && existing) {
    try {
      const r = await refreshLogin(existing)
      return applyLogin(r)
    } catch {
      clearAccessToken()
    }
  }

  if (!force && existing && !isTokenExpired()) return existing

  throw Object.assign(new Error('未登录'), { statusCode: 401 })
}

/** 开发环境快速登录（登录页按钮） */
export async function quickDevLogin(): Promise<string> {
  const r = await devLogin()
  return applyLogin(r)
}

export function goLoginPage() {
  const pages = getCurrentPages()
  // 冷启动时页面栈常为空；启动页已是登录页，此时再 reLaunch 会触发
  // 「routeDone with a webviewId is not found」
  if (!pages.length) return
  const cur = pages[pages.length - 1] as { route?: string } | undefined
  if (cur?.route?.includes('pages/login/index')) return
  uni.reLaunch({ url: '/pages/login/index' })
}
