import { API_BASE, API_PREFIX } from '@/config'
import { clearAccessToken, ensureLogin, getAccessToken, goLoginPage, hasValidToken } from '@/utils/auth'

type Method = 'GET' | 'POST' | 'PUT' | 'DELETE'

export class ApiError extends Error {
  constructor(
    message: string,
    public statusCode?: number,
    public code?: string,
    public retryAfterSeconds?: number,
  ) {
    super(message)
  }
}

/** 全站分析限流 / 队列忙 */
export function isSystemBusyError(e: unknown): boolean {
  const err = e as ApiError | undefined
  if (!err) return false
  if (err.statusCode === 429) return true
  if (err.code === 'SYSTEM_BUSY') return true
  return /SYSTEM_BUSY|业务高峰|服务正忙|稍后再提交/i.test(String(err.message || ''))
}

/** 忙时提示：约 X 秒后再试；引导配置个人模型（云端 API，非手机本地） */
export function formatSystemBusyToast(e: unknown): string {
  const err = e as ApiError | undefined
  const sec = err?.retryAfterSeconds
  const wait =
    typeof sec === 'number' && sec > 0
      ? sec >= 60
        ? `约 ${Math.ceil(sec / 60)} 分钟后再试`
        : `约 ${sec} 秒后再试`
      : '约 1 分钟后再试'
  return `当前分析排队较满，${wait}。也可在「设置 → AI 模型」配置个人模型（走云端 API，不限平台次数）`
}

export function request<T>(options: {
  url: string
  method?: Method
  data?: unknown
  header?: Record<string, string>
  skipAuth?: boolean
  /** 毫秒，默认 20s；问 AI 等长调用请调大 */
  timeout?: number
  _retried?: boolean
}): Promise<T> {
  const method = options.method ?? 'GET'
  const url = `${API_BASE}${API_PREFIX}${options.url}`
  const timeoutMs = options.timeout ?? 20000

  const run = (token: string): Promise<T> =>
    new Promise((resolve, reject) => {
      const header: Record<string, string> = {
        'Content-Type': 'application/json',
        ...options.header,
      }
      if (!options.skipAuth && token) {
        header.Authorization = `Bearer ${token}`
      }

      uni.request({
        url,
        method,
        data: options.data as UniApp.RequestOptions['data'],
        header,
        timeout: timeoutMs,
        success: async (res) => {
          // 微信小程序对 204 无 body 偶发异常，单独放行
          if (res.statusCode === 204 || res.statusCode === 205) {
            resolve(undefined as T)
            return
          }
          if (res.statusCode && res.statusCode >= 200 && res.statusCode < 300) {
            resolve(res.data as T)
            return
          }
          if (res.statusCode === 401 && !options.skipAuth) {
            clearAccessToken()
            goLoginPage()
            reject(new ApiError('请先登录', 401))
            return
          }
          const body = res.data as {
            title?: string
            detail?: string
            code?: string
            error?: string
            message?: string
            retryAfterSeconds?: number
          } | string
          const msg =
            typeof body === 'string'
              ? body
              : body?.detail ||
                body?.message ||
                body?.title ||
                `请求失败 (${res.statusCode})`
          const code = typeof body === 'object' && body ? body.code || body.error : undefined
          const retryAfter =
            typeof body === 'object' && body && typeof body.retryAfterSeconds === 'number'
              ? body.retryAfterSeconds
              : undefined
          reject(new ApiError(msg, res.statusCode, code, retryAfter))
        },
        fail: (err) => {
          const raw = err.errMsg || '网络错误'
          if (/timeout/i.test(raw)) {
            reject(new ApiError('请求超时，请稍后重试或检查网络/后端'))
            return
          }
          reject(new ApiError(raw))
        },
      })
    })

  if (options.skipAuth) return run('')

  if (!hasValidToken()) {
    goLoginPage()
    return Promise.reject(new ApiError('请先登录', 401))
  }

  return ensureLogin()
    .then((token) => run(token))
    .catch((e) => {
      if ((e as ApiError)?.statusCode === 401) goLoginPage()
      return Promise.reject(e)
    })
}

export function uploadFile(filePath: string, fileName?: string): Promise<{
  ossKey: string
  url: string
  sizeBytes: number
  contentType: string
}> {
  return (async () => {
    if (!hasValidToken()) {
      goLoginPage()
      throw new ApiError('请先登录', 401)
    }
    const token = await ensureLogin()
    return new Promise((resolve, reject) => {
      uni.uploadFile({
        url: `${API_BASE}${API_PREFIX}/homeworks/upload`,
        filePath,
        name: 'file',
        formData: fileName ? { fileName } : undefined,
        header: { Authorization: `Bearer ${token}` },
        success: (res) => {
          if (res.statusCode && res.statusCode >= 200 && res.statusCode < 300) {
            try {
              resolve(JSON.parse(res.data as string))
            } catch {
              reject(new ApiError('上传响应解析失败'))
            }
            return
          }
          if (res.statusCode === 401) {
            clearAccessToken()
            goLoginPage()
          }
          reject(new ApiError(res.data as string, res.statusCode))
        },
        fail: (err) => reject(new ApiError(err.errMsg || '上传失败')),
      })
    })
  })()
}
