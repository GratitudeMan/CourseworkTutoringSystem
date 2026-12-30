import { APP_CATALOG, getAppById, type AppItem } from '@/utils/appCatalog'

const STORAGE_KEY = 'home_app_favorites'
const MAX_FAVORITES = 8

function readIds(): string[] {
  try {
    const raw = uni.getStorageSync(STORAGE_KEY)
    if (Array.isArray(raw)) {
      return raw.map(String).filter((id) => !!getAppById(id))
    }
    if (typeof raw === 'string' && raw) {
      const parsed = JSON.parse(raw)
      if (Array.isArray(parsed)) {
        return parsed.map(String).filter((id) => !!getAppById(id))
      }
    }
  } catch {
    // ignore
  }
  return []
}

function writeIds(ids: string[]) {
  try {
    uni.setStorageSync(STORAGE_KEY, ids)
  } catch {
    // ignore
  }
}

export function listFavoriteIds(): string[] {
  return readIds()
}

export function listFavoriteApps(): AppItem[] {
  return readIds()
    .map((id) => getAppById(id))
    .filter((a): a is AppItem => !!a)
}

export function isFavorite(appId: string): boolean {
  return readIds().includes(appId)
}

export function toggleFavorite(appId: string): { favorited: boolean; list: string[] } {
  if (!APP_CATALOG.some((a) => a.id === appId)) {
    return { favorited: false, list: readIds() }
  }
  const cur = readIds()
  const idx = cur.indexOf(appId)
  if (idx >= 0) {
    cur.splice(idx, 1)
    writeIds(cur)
    return { favorited: false, list: cur }
  }
  if (cur.length >= MAX_FAVORITES) {
    uni.showToast({ title: `最多收藏 ${MAX_FAVORITES} 个`, icon: 'none' })
    return { favorited: false, list: cur }
  }
  cur.push(appId)
  writeIds(cur)
  return { favorited: true, list: cur }
}
