import { API_BASE } from '@/config'

/** 当前后端源（真机必须是局域网 IP，不能用 127.0.0.1） */
function uploadOrigin(): string {
  const base = (API_BASE || '').replace(/\/$/, '')
  return base || 'https://api.example.com'
}

function isLoopbackHost(host: string): boolean {
  const h = host.toLowerCase()
  return (
    h.startsWith('127.0.0.1') ||
    h.startsWith('localhost') ||
    h.startsWith('[::1]') ||
    h.startsWith('0.0.0.0')
  )
}

/**
 * 把后端返回的 /uploads/...（或误带的 http://127.0.0.1/...）拼成当前可访问地址。
 * 真机调试时必须把 loopback 重写到电脑局域网 IP，否则图片空白。
 */
export function resolveMediaUrl(path?: string | null): string {
  if (!path) return ''
  const raw = String(path).trim()
  if (!raw) return ''
  if (raw.startsWith('data:') || raw.startsWith('wxfile:') || raw.startsWith('file:')) return raw

  const origin = uploadOrigin()

  const abs = raw.match(/^(https?:\/\/)([^/?#]+)(\/[^?#]*)?(\?[^#]*)?(#.*)?$/i)
  if (abs) {
    const host = abs[2] || ''
    const pathname = abs[3] || '/'
    const query = abs[4] || ''
    const hash = abs[5] || ''
    if (isLoopbackHost(host)) {
      return `${origin}${pathname.startsWith('/') ? pathname : `/${pathname}`}${query}${hash}`
    }
    return raw
  }

  let p = raw.startsWith('/') ? raw : `/${raw}`
  // 直接存的 cropKey：homework/2/.../xxx.png
  if (!p.startsWith('/uploads')) {
    p = `/uploads${p}`
  }
  return `${origin}${p}`
}
