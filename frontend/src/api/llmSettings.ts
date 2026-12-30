import { API_BASE, API_PREFIX } from '@/config'
import { ApiError, request } from '@/utils/request'
import { ensureLogin, getAccessToken, goLoginPage, hasValidToken } from '@/utils/auth'

export interface LlmProviderInfo {
  id: string
  name: string
  defaultBaseUrl: string
  defaultModel: string
  hint: string
  supportsVision: boolean
  models: string[]
  baseUrls: string[]
  /** 本产品中可胜任的能力 */
  canDo: string[]
  /** 不适合或做不到的能力 */
  cannotDo: string[]
}

export interface UserLlmSettings {
  provider: string
  providerName: string
  baseUrl?: string | null
  model: string
  apiKeyMasked: string
  hasApiKey: boolean
  enabled: boolean
  effectiveRouteHint: string
}

export interface LlmConnectionTestResult {
  ok: boolean
  provider: string
  model: string
  message: string
  latencyMs?: number | null
}

function asStringList(v: unknown): string[] {
  if (Array.isArray(v)) return v.map((x) => String(x)).filter(Boolean)
  return []
}

function normalizeProvider(raw: Record<string, unknown>): LlmProviderInfo {
  const models = asStringList(raw.models ?? raw.Models)
  const baseUrls = asStringList(raw.baseUrls ?? raw.BaseUrls)
  const canDo = asStringList(raw.canDo ?? raw.CanDo)
  const cannotDo = asStringList(raw.cannotDo ?? raw.CannotDo)
  const defaultModel = String(raw.defaultModel ?? raw.DefaultModel ?? models[0] ?? '')
  const defaultBaseUrl = String(raw.defaultBaseUrl ?? raw.DefaultBaseUrl ?? baseUrls[0] ?? '')
  const supportsVision = Boolean(raw.supportsVision ?? raw.SupportsVision)
  return {
    id: String(raw.id ?? raw.Id ?? ''),
    name: String(raw.name ?? raw.Name ?? ''),
    defaultBaseUrl,
    defaultModel,
    hint: String(raw.hint ?? raw.Hint ?? ''),
    supportsVision,
    models: models.length ? models : defaultModel ? [defaultModel] : [],
    baseUrls: baseUrls.length ? baseUrls : defaultBaseUrl ? [defaultBaseUrl] : [],
    canDo,
    cannotDo,
  }
}

export async function fetchLlmProviders() {
  const list = await request<Record<string, unknown>[]>({ url: '/llm-settings/providers' })
  return (list || []).map((x) => normalizeProvider(x))
}

/** Returns null when no settings saved (HTTP 204). */
export async function fetchLlmSettings(): Promise<UserLlmSettings | null> {
  if (!hasValidToken()) {
    goLoginPage()
    throw new ApiError('请先登录', 401)
  }
  const token = await ensureLogin()
  return new Promise((resolve, reject) => {
    uni.request({
      url: `${API_BASE}${API_PREFIX}/llm-settings`,
      method: 'GET',
      header: {
        Authorization: `Bearer ${token || getAccessToken()}`,
      },
      success: (res) => {
        if (res.statusCode === 204) {
          resolve(null)
          return
        }
        if (res.statusCode && res.statusCode >= 200 && res.statusCode < 300) {
          resolve(res.data as UserLlmSettings)
          return
        }
        reject(new ApiError('加载模型设置失败', res.statusCode))
      },
      fail: (err) => reject(new ApiError(err.errMsg || '网络错误')),
    })
  })
}

export function saveLlmSettings(body: {
  provider: string
  baseUrl?: string | null
  model: string
  apiKey?: string | null
  enabled: boolean
}) {
  return request<UserLlmSettings>({
    url: '/llm-settings',
    method: 'PUT',
    data: body,
  })
}

export function deleteLlmSettings() {
  return request<void>({
    url: '/llm-settings',
    method: 'DELETE',
  })
}

export function testLlmSettings(body?: {
  provider?: string
  baseUrl?: string | null
  model?: string
  apiKey?: string
}) {
  return request<LlmConnectionTestResult>({
    url: '/llm-settings/test',
    method: 'POST',
    data: body || {},
  })
}
