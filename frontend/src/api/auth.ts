import { API_BASE, API_PREFIX } from '@/config'
import type { LoginResponse, LoginUser } from '@/utils/authTypes'

export type { LoginResponse, LoginUser } from '@/utils/authTypes'

export interface CaptchaResponse {
  captchaId: string
  imageBase64: string
}

/** 勿引用 utils/request / utils/auth，避免与 refreshLogin 形成循环依赖（MP 会报 __global of null） */
function readToken(): string {
  try {
    return String(uni.getStorageSync('access_token') || '')
  } catch {
    return ''
  }
}

function requestJson<T>(
  method: 'GET' | 'POST' | 'PUT',
  path: string,
  data?: unknown,
  token?: string,
): Promise<T> {
  return new Promise((resolve, reject) => {
    const header: Record<string, string> = { 'Content-Type': 'application/json' }
    if (token) header.Authorization = `Bearer ${token}`
    uni.request({
      url: `${API_BASE}${API_PREFIX}${path}`,
      method,
      data: (data ?? {}) as UniApp.RequestOptions['data'],
      header,
      timeout: 20000,
      success: (res) => {
        if (res.statusCode && res.statusCode >= 200 && res.statusCode < 300) {
          resolve(res.data as T)
          return
        }
        const msg =
          typeof res.data === 'string'
            ? res.data
            : (res.data as { detail?: string; title?: string })?.detail ||
              (res.data as { title?: string })?.title ||
              `请求失败 (${res.statusCode})`
        reject(new Error(msg))
      },
      fail: (err) => {
        const raw = err.errMsg || '网络错误'
        if (/timeout/i.test(raw)) {
          reject(new Error(`请求超时，请确认后端已启动（${API_BASE || '未配置 API_BASE'}）`))
          return
        }
        reject(new Error(raw))
      },
    })
  })
}

function postJson<T>(path: string, data?: unknown, token?: string): Promise<T> {
  return requestJson<T>('POST', path, data, token)
}

function getJson<T>(path: string): Promise<T> {
  return requestJson<T>('GET', path)
}

export function fetchCaptcha() {
  return getJson<CaptchaResponse>('/auth/captcha')
}

export function devLogin(openId?: string) {
  return postJson<LoginResponse>('/auth/dev/login', { openId: openId || undefined })
}

export function wechatLogin(opts: {
  code: string
  phoneCode?: string
  nickName?: string
  avatarUrl?: string
  /** 开发兜底：无 getPhoneNumber 权限时手工传入 */
  phone?: string
}) {
  return postJson<LoginResponse>('/auth/wechat/login', {
    code: opts.code,
    phoneCode: opts.phoneCode || undefined,
    nickName: opts.nickName || undefined,
    avatarUrl: opts.avatarUrl || undefined,
    phone: opts.phone || undefined,
  })
}

/** 上传微信 chooseAvatar 的本地临时图，返回可持久访问的 URL */
export function uploadAuthAvatar(filePath: string): Promise<string> {
  return new Promise((resolve, reject) => {
    uni.uploadFile({
      url: `${API_BASE}${API_PREFIX}/auth/avatar`,
      filePath,
      name: 'file',
      success: (res) => {
        if (!(res.statusCode && res.statusCode >= 200 && res.statusCode < 300)) {
          reject(new Error(`头像上传失败 (${res.statusCode})`))
          return
        }
        try {
          const data = typeof res.data === 'string' ? JSON.parse(res.data) : res.data
          const url = (data as { url?: string })?.url
          if (!url) {
            reject(new Error('头像上传未返回地址'))
            return
          }
          resolve(url)
        } catch {
          reject(new Error('头像上传响应无效'))
        }
      },
      fail: (err) => reject(new Error(err.errMsg || '头像上传网络错误')),
    })
  })
}

export function passwordLogin(
  userName: string,
  password: string,
  captchaId: string,
  captchaCode: string,
) {
  return postJson<LoginResponse>('/auth/password/login', {
    userName,
    password,
    captchaId,
    captchaCode,
  })
}

/** 首次设置登录密码（需已登录） */
export function setLoginPassword(password: string) {
  const token = readToken()
  if (!token) return Promise.reject(new Error('请先登录'))
  return requestJson<LoginUser>('POST', '/auth/password/set', { password }, token)
}

export function sendSmsCode(phone: string) {
  return postJson<{ message: string }>('/auth/sms/send', { phone })
}

export function phoneLogin(phone: string, smsCode: string) {
  return postJson<LoginResponse>('/auth/phone/login', { phone, smsCode })
}

export function sendEmailCode(email: string) {
  return postJson<{ message: string }>('/auth/email/send', { email })
}

export function emailLogin(email: string, emailCode: string) {
  return postJson<LoginResponse>('/auth/email/login', { email, emailCode })
}

export function refreshLogin(token: string) {
  return postJson<LoginResponse>('/auth/refresh', {}, token)
}

export function fetchAuthMe() {
  const token = readToken()
  if (!token) return Promise.reject(new Error('请先登录'))
  return requestJson<LoginUser>('GET', '/auth/me', undefined, token)
}


export function updateAuthAccount(phone?: string, userName?: string) {
  const token = readToken()
  if (!token) return Promise.reject(new Error('请先登录'))
  return requestJson<LoginUser>('PUT', '/auth/me/account', { phone, userName }, token)
}
