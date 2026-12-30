/**
 * 客户端图片缓存（按 ossKey）
 * - 不替代服务端存图；仅用于展示、减流量
 * - 索引存 Storage；文件写 USER_DATA_PATH/media_cache/
 */

const INDEX_KEY = 'media_cache_index_v1'
const CACHE_DIR = 'media_cache'
/** 总容量上限约 80MB */
const MAX_TOTAL_BYTES = 80 * 1024 * 1024

export type ImageCacheMeta = {
  homeworkId?: number
}

export type ImageCacheEntry = {
  path: string
  size: number
  savedAt: number
  lastAccessAt: number
  homeworkId?: number
}

type ImageCacheIndex = Record<string, ImageCacheEntry>

function userDataRoot(): string {
  try {
    const w = (globalThis as unknown as { wx?: { env?: { USER_DATA_PATH?: string } } }).wx
    if (w?.env?.USER_DATA_PATH) return w.env.USER_DATA_PATH
  } catch {
    /* ignore */
  }
  return ''
}

function fs() {
  return uni.getFileSystemManager()
}

function readIndex(): ImageCacheIndex {
  try {
    const raw = uni.getStorageSync(INDEX_KEY)
    if (!raw) return {}
    if (typeof raw === 'string') {
      const parsed = JSON.parse(raw) as ImageCacheIndex
      return parsed && typeof parsed === 'object' ? parsed : {}
    }
    if (typeof raw === 'object') return raw as ImageCacheIndex
  } catch {
    /* ignore */
  }
  return {}
}

function writeIndex(index: ImageCacheIndex) {
  try {
    uni.setStorageSync(INDEX_KEY, index)
  } catch {
    /* quota / ignore */
  }
}

function ensureCacheDir(root: string): string {
  const dir = `${root}/${CACHE_DIR}`
  try {
    fs().accessSync(dir)
  } catch {
    try {
      fs().mkdirSync(dir, true)
    } catch {
      /* ignore */
    }
  }
  return dir
}

function fileExists(path: string): boolean {
  try {
    fs().accessSync(path)
    return true
  } catch {
    return false
  }
}

function safeUnlink(path: string) {
  try {
    fs().unlinkSync(path)
  } catch {
    /* ignore */
  }
}

/** 从任意 URL / /uploads/... / ossKey 提取稳定缓存键 */
export function toOssKey(pathOrUrl?: string | null): string {
  if (!pathOrUrl) return ''
  let s = String(pathOrUrl).trim()
  if (!s) return ''
  if (
    s.startsWith('data:') ||
    s.startsWith('wxfile:') ||
    s.startsWith('file:') ||
    s.startsWith('blob:')
  ) {
    return ''
  }

  const abs = s.match(/^https?:\/\/[^/?#]+(\/[^?#]*)/i)
  if (abs) s = abs[1] || s

  s = s.replace(/^\/+/, '')
  if (s.startsWith('uploads/')) s = s.slice('uploads/'.length)
  // 去掉 query/hash
  s = s.split('?')[0].split('#')[0]
  return s
}

function extFromKey(ossKey: string, fallback = 'png'): string {
  const m = ossKey.match(/\.([a-zA-Z0-9]{1,5})$/)
  return (m?.[1] || fallback).toLowerCase()
}

function hashKey(input: string): string {
  let h = 0
  for (let i = 0; i < input.length; i++) h = (Math.imul(31, h) + input.charCodeAt(i)) | 0
  return (h >>> 0).toString(16)
}

function destPathFor(ossKey: string, ext: string): string {
  const root = userDataRoot()
  if (!root) return ''
  const dir = ensureCacheDir(root)
  return `${dir}/${hashKey(ossKey)}.${ext}`
}

function totalBytes(index: ImageCacheIndex): number {
  let n = 0
  for (const e of Object.values(index)) n += e.size || 0
  return n
}

function removeEntry(index: ImageCacheIndex, key: string) {
  const e = index[key]
  if (e?.path) safeUnlink(e.path)
  delete index[key]
}

/** LRU：超容量时删最久未访问的 */
function evictUntilFit(index: ImageCacheIndex, needBytes: number) {
  const limit = Math.max(0, MAX_TOTAL_BYTES - needBytes)
  while (totalBytes(index) > limit) {
    const keys = Object.keys(index)
    if (!keys.length) break
    let worst = keys[0]
    let worstAt = index[worst]?.lastAccessAt ?? 0
    for (const k of keys) {
      const at = index[k]?.lastAccessAt ?? 0
      if (at < worstAt) {
        worst = k
        worstAt = at
      }
    }
    removeEntry(index, worst)
  }
}

/**
 * 命中本地缓存则返回本地路径，并刷新 lastAccess。
 * 未命中或文件丢失返回空字符串。
 */
export function getCachedImagePath(pathOrUrl?: string | null): string {
  const key = toOssKey(pathOrUrl)
  if (!key) return ''
  const index = readIndex()
  const entry = index[key]
  if (!entry?.path) return ''
  if (!fileExists(entry.path)) {
    removeEntry(index, key)
    writeIndex(index)
    return ''
  }
  entry.lastAccessAt = Date.now()
  index[key] = entry
  writeIndex(index)
  return entry.path
}

function putEntry(ossKey: string, localPath: string, size: number, meta?: ImageCacheMeta): string {
  const key = toOssKey(ossKey)
  if (!key || !localPath) return ''
  const index = readIndex()
  if (index[key]?.path && index[key].path !== localPath) {
    safeUnlink(index[key].path)
  }
  evictUntilFit(index, size)
  const now = Date.now()
  index[key] = {
    path: localPath,
    size,
    savedAt: now,
    lastAccessAt: now,
    homeworkId: meta?.homeworkId,
  }
  writeIndex(index)
  return localPath
}

function copyFileAsync(src: string, dest: string): Promise<void> {
  return new Promise((resolve, reject) => {
    fs().copyFile({
      srcPath: src,
      destPath: dest,
      success: () => resolve(),
      fail: (err) => reject(err),
    })
  })
}

function writeBase64Async(dest: string, b64: string): Promise<void> {
  return new Promise((resolve, reject) => {
    fs().writeFile({
      filePath: dest,
      data: b64,
      encoding: 'base64',
      success: () => resolve(),
      fail: (err) => reject(err),
    })
  })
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

function sniffExt(buf: ArrayBuffer): string {
  const u = new Uint8Array(buf)
  if (u.length >= 3 && u[0] === 0xff && u[1] === 0xd8 && u[2] === 0xff) return 'jpg'
  if (u.length >= 8 && u[0] === 0x89 && u[1] === 0x50 && u[2] === 0x4e && u[3] === 0x47) return 'png'
  if (u.length >= 4 && u[0] === 0x47 && u[1] === 0x49 && u[2] === 0x46) return 'gif'
  if (u.length >= 4 && u[0] === 0x52 && u[1] === 0x49 && u[2] === 0x46 && u[3] === 0x46) return 'webp'
  return 'png'
}

/** 上传成功后：把本地临时图按 ossKey 落入持久缓存 */
export async function putImageFromLocalFile(
  ossKey: string,
  localTempPath: string,
  meta?: ImageCacheMeta,
): Promise<string> {
  const key = toOssKey(ossKey)
  if (!key || !localTempPath) return ''
  if (!userDataRoot()) {
    // H5 / 无 USER_DATA_PATH：无法持久化，直接记临时路径（进程内可用）
    return putEntry(key, localTempPath, 0, meta)
  }
  const ext = extFromKey(key)
  const dest = destPathFor(key, ext)
  if (!dest) return ''
  try {
    await copyFileAsync(localTempPath, dest)
  } catch {
    // copy 失败时尝试读再写
    const b64 = await new Promise<string>((resolve, reject) => {
      fs().readFile({
        filePath: localTempPath,
        encoding: 'base64',
        success: (res) => resolve(String(res.data || '')),
        fail: reject,
      })
    })
    await writeBase64Async(dest, b64)
  }
  let size = 0
  try {
    const st = fs().statSync(dest) as { size?: number }
    size = Number(st.size || 0)
  } catch {
    size = 0
  }
  return putEntry(key, dest, size, meta)
}

/** 首次远程拉取成功后写入缓存 */
export async function putImageFromArrayBuffer(
  ossKeyOrUrl: string,
  buf: ArrayBuffer,
  meta?: ImageCacheMeta,
): Promise<string> {
  const key = toOssKey(ossKeyOrUrl)
  if (!key || !buf?.byteLength) return ''
  if (!userDataRoot()) return ''
  const ext = sniffExt(buf) || extFromKey(key)
  const dest = destPathFor(key, ext)
  if (!dest) return ''
  await writeBase64Async(dest, arrayBufferToBase64(buf))
  return putEntry(key, dest, buf.byteLength, meta)
}

/** downloadFile 得到的临时文件 → 持久化 */
export async function putImageFromTempFile(
  ossKeyOrUrl: string,
  tempFilePath: string,
  meta?: ImageCacheMeta,
): Promise<string> {
  return putImageFromLocalFile(toOssKey(ossKeyOrUrl) || ossKeyOrUrl, tempFilePath, meta)
}

export function removeCachedImage(pathOrUrl?: string | null) {
  const key = toOssKey(pathOrUrl)
  if (!key) return
  const index = readIndex()
  if (!index[key]) return
  removeEntry(index, key)
  writeIndex(index)
}

/** 按作业清理（删作业时可选调用） */
export function removeCachedByHomework(homeworkId: number) {
  if (!homeworkId) return
  const index = readIndex()
  let changed = false
  for (const [k, e] of Object.entries(index)) {
    if (e.homeworkId === homeworkId) {
      removeEntry(index, k)
      changed = true
    }
  }
  if (changed) writeIndex(index)
}

/** 作业创建成功后，给已缓存的上传图打上 homeworkId，便于删除时清理 */
export function tagCachedHomework(ossKeys: string[], homeworkId: number) {
  if (!homeworkId || !ossKeys?.length) return
  const index = readIndex()
  let changed = false
  for (const raw of ossKeys) {
    const key = toOssKey(raw)
    if (!key || !index[key]) continue
    index[key] = { ...index[key], homeworkId }
    changed = true
  }
  if (changed) writeIndex(index)
}

export function clearImageCache() {
  const index = readIndex()
  for (const k of Object.keys(index)) removeEntry(index, k)
  writeIndex({})
  const root = userDataRoot()
  if (!root) return
  const dir = `${root}/${CACHE_DIR}`
  try {
    const files = fs().readdirSync(dir) as string[]
    for (const name of files || []) safeUnlink(`${dir}/${name}`)
  } catch {
    /* ignore */
  }
}

export function getImageCacheStats(): { count: number; bytes: number } {
  const index = readIndex()
  return { count: Object.keys(index).length, bytes: totalBytes(index) }
}
