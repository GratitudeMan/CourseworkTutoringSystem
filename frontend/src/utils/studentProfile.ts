import type { StudentProfile } from '@/api/students'



const READY_KEY = 'student_profile_ready'



/** 小学三年级～初中三年级 */

export const GRADE_OPTIONS = [

  { value: 3, label: '小学三年级' },

  { value: 4, label: '小学四年级' },

  { value: 5, label: '小学五年级' },

  { value: 6, label: '小学六年级' },

  { value: 7, label: '初中一年级' },

  { value: 8, label: '初中二年级' },

  { value: 9, label: '初中三年级' },

] as const



/** 1=上学期 2=下学期 */

export const SEMESTER_OPTIONS = [

  { value: 1, label: '上学期' },

  { value: 2, label: '下学期' },

] as const



const PLACEHOLDER_NAMES = new Set(['', '未设置', '孩子', '昵称', '请填写'])



/**

 * 按中国大陆常见学制自动识别学期：

 * 2–7 月 → 下学期；其余（含 8 月暑假与 9–1 月）→ 上学期

 */

export function detectSemester(date = new Date()): 1 | 2 {

  const m = date.getMonth() + 1

  return m >= 2 && m <= 7 ? 2 : 1

}



export function semesterLabel(semester: number): string {

  if (semester === 2) return '下学期'

  if (semester === 1) return '上学期'

  return ''

}



export function gradeLabel(grade: number): string {

  const hit = GRADE_OPTIONS.find((g) => g.value === grade)

  if (hit) return hit.label

  if (grade >= 1 && grade <= 6) return `小学${['', '一', '二', '三', '四', '五', '六'][grade]}年级`

  if (grade === 7) return '初中一年级'

  if (grade === 8) return '初中二年级'

  if (grade === 9) return '初中三年级'

  return grade > 0 ? `${grade}年级` : ''

}



/** 年级 + 学期，如「小学五年级 · 下学期」 */

export function gradeSemesterLabel(grade: number, semester?: number | null): string {

  const g = gradeLabel(grade)

  if (!g) return ''

  const s = semesterLabel(semester ?? 0)

  return s ? `${g} · ${s}` : g

}



export function isProfileComplete(p: StudentProfile | null | undefined): boolean {

  if (!p) return false

  const name = (p.nickName || '').trim()

  if (!name || PLACEHOLDER_NAMES.has(name)) return false

  if (p.grade < 3 || p.grade > 9) return false

  return true

}



export function getLocalProfileReady(): boolean {

  try {

    return uni.getStorageSync(READY_KEY) === '1'

  } catch {

    return false

  }

}



export function setLocalProfileReady(ready: boolean) {

  try {

    if (ready) uni.setStorageSync(READY_KEY, '1')

    else uni.removeStorageSync(READY_KEY)

  } catch {

    // ignore

  }

}



/** 档案完整则同步本地标记；未完整则要求走引导（除非仅编辑） */

export function syncProfileGate(p: StudentProfile | null | undefined): boolean {

  const ok = isProfileComplete(p)

  if (ok) setLocalProfileReady(true)

  return ok

}


