import type { TrainingItem, TrainingPlan } from '@/api/training'

export interface TrainingSummary {
  level: 'excellent' | 'good' | 'weak'
  levelText: string
  paragraph: string
  weakTypes: string[]
  tips: string[]
}

export function buildTrainingSummary(plan: TrainingPlan): TrainingSummary {
  const items = plan.items ?? []
  const total = plan.questionCount || items.length || 0
  const correct = items.filter((i) => i.answered && i.isCorrect).length
  const wrong = items.filter((i) => i.answered && i.isCorrect === false).length
  const accuracy = total <= 0 ? 0 : Math.round((correct * 100) / total)

  const weakTypes = rankWrongTypes(items)
  const level =
    accuracy >= 80 ? 'excellent' : accuracy >= 60 ? 'good' : 'weak'
  const levelText =
    level === 'excellent' ? '掌握较好' : level === 'good' ? '基本过关' : '需要巩固'

  const typeHint =
    plan.targetTypes?.length > 0 ? plan.targetTypes.slice(0, 3).join('、') : '本次题型'

  let paragraph = ''
  if (total === 0) {
    paragraph = '暂无训练数据。'
  } else if (wrong === 0) {
    paragraph = `本次共完成 ${total} 题，全部答对，正确率 ${accuracy}%。「${typeHint}」掌握得很扎实，可以继续挑战新题或复习其它薄弱点。`
  } else if (weakTypes.length > 0) {
    paragraph = `本次共完成 ${total} 题，正确 ${correct} 题、错误 ${wrong} 题，正确率 ${accuracy}%。错题主要集中在「${weakTypes.join('、')}」，建议先看懂解析再针对该题型加练 1 组。`
  } else {
    paragraph = `本次共完成 ${total} 题，正确 ${correct} 题、错误 ${wrong} 题，正确率 ${accuracy}%。建议把错题解析过一遍，再做一组同类型巩固。`
  }

  const tips: string[] = []
  if (level === 'excellent') {
    tips.push('保持节奏，可适当提高难度或换题型')
    tips.push('抽空复习错题本，防止回生')
  } else if (level === 'good') {
    tips.push('先对照错题解析，弄清错因再重练')
    if (weakTypes[0]) tips.push(`优先加练「${weakTypes[0]}」`)
    tips.push('完成后再做一次同类型训练包验证')
  } else {
    tips.push('不必着急，先把每道错题的步骤走通')
    if (weakTypes[0]) tips.push(`本周重点突破「${weakTypes[0]}」`)
    tips.push('可用「问 AI 老师」把卡点讲清楚')
  }

  return { level, levelText, paragraph, weakTypes, tips }
}

function rankWrongTypes(items: TrainingItem[]): string[] {
  const map = new Map<string, number>()
  for (const i of items) {
    if (!(i.answered && i.isCorrect === false)) continue
    const name = i.questionTypeName || '其它'
    map.set(name, (map.get(name) || 0) + 1)
  }
  return [...map.entries()]
    .sort((a, b) => b[1] - a[1])
    .map(([name]) => name)
    .slice(0, 3)
}
