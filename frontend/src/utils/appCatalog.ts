/** 应用页 / 首页收藏共用目录 */

export interface AppItem {
  id: string
  title: string
  meta: string
  icon: string
  url: string
}

export const APP_CATALOG: AppItem[] = [
  {
    id: 'wrong-book',
    title: '错题本',
    meta: '按知识点整理错题',
    icon: '/static/icons/notebook.png',
    url: '/pages/wrong-book/list',
  },
  {
    id: 'training',
    title: '靶向训练',
    meta: '精准练习 弱项提升',
    icon: '/static/icons/target.png',
    url: '/pages/training/list',
  },
  {
    id: 'history',
    title: '作业历史',
    meta: '查看过往作业记录',
    icon: '/static/icons/history.png',
    url: '/pages/history/index',
  },
  {
    id: 'parent',
    title: '学情',
    meta: '学习数据 进步看得见',
    icon: '/static/icons/chart.png',
    url: '/pages/parent/index',
  },
]

export function getAppById(id: string): AppItem | undefined {
  return APP_CATALOG.find((a) => a.id === id)
}
