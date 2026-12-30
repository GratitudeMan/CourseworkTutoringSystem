import { getAccessToken } from '@/utils/auth'
import {
  getCachedImagePath,
  putImageFromArrayBuffer,
  putImageFromTempFile,
  removeCachedImage,
  toOssKey,
} from '@/utils/imageCache'
import { resolveMediaUrl } from '@/utils/mediaUrl'

function authHeader(): Record<string, string> {
  const token = getAccessToken()
  return token ? { Authorization: `Bearer ${token}` } : {}
}

/** 内存二级缓存：远程 URL → 本地可展示路径 */
const memory = new Map<string, string>()
/** 同 key 并发去重 */
const inflight = new Map<string, Promise<string>>()

function isWebRuntime(): boolean {
  try {
    const info = uni.getSystemInfoSync() as UniApp.GetSystemInfoResult & { uniPlatform?: string }
    return info.uniPlatform === 'web' || info.platform === 'web'
  } catch {
    return typeof window !== 'undefined' && typeof document !== 'undefined'
  }
}

function sniffExt(buf: ArrayBuffer): { mime: string; ext: string } {
  const u = new Uint8Array(buf)
  if (u.length >= 3 && u[0] === 0xff && u[1] === 0xd8 && u[2] === 0xff)
    return { mime: 'image/jpeg', ext: 'jpg' }
  if (u.length >= 8 && u[0] === 0x89 && u[1] === 0x50 && u[2] === 0x4e && u[3] === 0x47)
    return { mime: 'image/png', ext: 'png' }
  if (u.length >= 4 && u[0] === 0x47 && u[1] === 0x49 && u[2] === 0x46)
    return { mime: 'image/gif', ext: 'gif' }
  if (u.length >= 4 && u[0] === 0x52 && u[1] === 0x49 && u[2] === 0x46 && u[3] === 0x46)
    return { mime: 'image/webp', ext: 'webp' }
  return { mime: 'image/png', ext: 'png' }
}

function arrayBufferToBase64(data: ArrayBuffer): string {
  const anyUni = uni as typeof uni & { arrayBufferToBase64?: (b: ArrayBuffer) => string }
  if (typeof anyUni.arrayBufferToBase64 === 'function') return anyUni.arrayBufferToBase64(data)
  const bytes = new Uint8Array(data)
  let binary = ''
  const chunk = 0x8000
  for (let i = 0; i < bytes.length; i += chunk) {
    binary += String.fromCharCode(...bytes.subarray(i, i + chunk))
  }
  if (typeof btoa === 'function') return btoa(binary)
  throw new Error('arrayBufferToBase64 unavailable')
}

function downloadToTemp(url: string): Promise<string> {
  return new Promise((resolve, reject) => {
    uni.downloadFile({
      url,
      header: authHeader(),
      success: (res) => {
        if (res.statusCode >= 200 && res.statusCode < 300 && res.tempFilePath) {
          resolve(res.tempFilePath)
          return
        }
        reject(new Error(`download status ${res.statusCode}`))
      },
      fail: (err) => reject(err),
    })
  })
}

async function fetchViaRequest(url: string, cacheKey: string): Promise<string> {
  const buf = await new Promise<ArrayBuffer>((resolve, reject) => {
    uni.request({
      url,
      method: 'GET',
      responseType: 'arraybuffer',
      header: authHeader(),
      success: (res) => {
        const code = res.statusCode ?? 0
        if (code >= 400) {
          reject(new Error(`http ${code}`))
          return
        }
        const data = res.data as ArrayBuffer
        if (!data || !(data instanceof ArrayBuffer) || data.byteLength === 0) {
          reject(new Error('empty image body'))
          return
        }
        resolve(data)
      },
      fail: (err) => reject(err),
    })
  })

  const { mime } = sniffExt(buf)
  try {
    const local = await putImageFromArrayBuffer(cacheKey || url, buf)
    if (local) return local
  } catch (e) {
    console.warn('imageCache put failed', e)
  }
  return `data:${mime};base64,${arrayBufferToBase64(buf)}`
}

/**
 * 把后端 /uploads 或绝对地址变成 <image> 可用的本地路径。
 * 优先读 ossKey 本地持久缓存 → request 落盘 → downloadFile。
 */
export async function loadMediaForDisplay(path?: string | null): Promise<string> {
  const url = resolveMediaUrl(path)
  if (!url) return ''
  if (
    url.startsWith('data:') ||
    url.startsWith('wxfile:') ||
    url.startsWith('file:') ||
    url.startsWith('blob:')
  ) {
    return url
  }

  const ossKey = toOssKey(path) || toOssKey(url)
  const memKey = ossKey || url

  const memHit = memory.get(memKey)
  if (memHit) return memHit

  const diskHit = getCachedImagePath(ossKey || path || url)
  if (diskHit) {
    memory.set(memKey, diskHit)
    return diskHit
  }

  if (isWebRuntime()) {
    memory.set(memKey, url)
    return url
  }

  const pending = inflight.get(memKey)
  if (pending) return pending

  const job = (async () => {
    try {
      const local = await fetchViaRequest(url, ossKey || url)
      memory.set(memKey, local)
      return local
    } catch (e) {
      console.warn('loadMedia request failed, try downloadFile', url, e)
      if (String(e).includes('http 404') || String(e).includes('http 401')) {
        removeCachedImage(ossKey || path)
      }
    }

    try {
      const temp = await downloadToTemp(url)
      let local = temp
      try {
        local = (await putImageFromTempFile(ossKey || url, temp)) || temp
      } catch {
        /* keep temp */
      }
      memory.set(memKey, local)
      return local
    } catch (e) {
      console.warn('loadMedia downloadFile failed', url, e)
    }

    return url
  })().finally(() => {
    inflight.delete(memKey)
  })

  inflight.set(memKey, job)
  return job
}

export function clearMediaDisplayCache(): void {
  memory.clear()
  inflight.clear()
}

export { clearImageCache, putImageFromLocalFile, removeCachedByHomework, toOssKey } from '@/utils/imageCache'
