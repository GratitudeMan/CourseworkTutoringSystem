const KEY = 'pending_analyses'
const LEGACY_KEY = 'pending_analysis'

export interface PendingAnalysis {
  taskId: number
  homeworkId: number
}

function normalize(list: PendingAnalysis[]): PendingAnalysis[] {
  const seen = new Set<number>()
  const out: PendingAnalysis[] = []
  for (const item of list) {
    const taskId = Number(item?.taskId || 0)
    const homeworkId = Number(item?.homeworkId || 0)
    if (!taskId || !homeworkId || seen.has(homeworkId)) continue
    seen.add(homeworkId)
    out.push({ taskId, homeworkId })
  }
  return out
}

function readRaw(): PendingAnalysis[] {
  try {
    const multi = uni.getStorageSync(KEY)
    if (Array.isArray(multi) && multi.length) {
      return normalize(multi as PendingAnalysis[])
    }
  } catch {
    /* ignore */
  }
  try {
    const legacy = uni.getStorageSync(LEGACY_KEY) as PendingAnalysis | undefined
    if (legacy?.taskId && legacy?.homeworkId) {
      const one = normalize([legacy])
      writeAll(one)
      try {
        uni.removeStorageSync(LEGACY_KEY)
      } catch {
        /* ignore */
      }
      return one
    }
  } catch {
    /* ignore */
  }
  return []
}

function writeAll(list: PendingAnalysis[]) {
  const next = normalize(list)
  if (!next.length) {
    try {
      uni.removeStorageSync(KEY)
    } catch {
      /* ignore */
    }
    try {
      uni.removeStorageSync(LEGACY_KEY)
    } catch {
      /* ignore */
    }
    return
  }
  uni.setStorageSync(KEY, next)
}

/** 追加或更新一条进行中任务（同一 homework 只保留最新 task） */
export function setPendingAnalysis(taskId: number, homeworkId: number) {
  if (!taskId || !homeworkId) return
  const list = readRaw().filter((x) => x.homeworkId !== homeworkId)
  list.unshift({ taskId, homeworkId })
  writeAll(list)
}

export function listPendingAnalyses(): PendingAnalysis[] {
  return readRaw()
}

/** 兼容旧调用：返回最近一条 */
export function getPendingAnalysis(): PendingAnalysis | null {
  const list = readRaw()
  return list[0] || null
}

/** 清除全部，或按 homeworkId / taskId 清除一条 */
export function clearPendingAnalysis(id?: number) {
  if (id == null || !id) {
    writeAll([])
    return
  }
  writeAll(readRaw().filter((x) => x.homeworkId !== id && x.taskId !== id))
}

export function removePendingAnalysis(homeworkId: number) {
  if (!homeworkId) return
  clearPendingAnalysis(homeworkId)
}
