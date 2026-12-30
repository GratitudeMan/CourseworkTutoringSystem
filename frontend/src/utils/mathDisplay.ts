/**
 * 将 LaTeX / 混排文本转为家长可读文案（全端可用，尤其微信小程序无 KaTeX）。
 */

const MATH_SPLIT_RE = /(\$\$[\s\S]+?\$\$|\$[^$\n]+?\$)/g

const SUP_MAP: Record<string, string> = {
  '0': '⁰', '1': '¹', '2': '²', '3': '³', '4': '⁴',
  '5': '⁵', '6': '⁶', '7': '⁷', '8': '⁸', '9': '⁹', '-': '⁻',
}
const SUB_MAP: Record<string, string> = {
  '0': '₀', '1': '₁', '2': '₂', '3': '₃', '4': '₄',
  '5': '₅', '6': '₆', '7': '₇', '8': '₈', '9': '₉', '-': '₋',
}

function toSuperscript(num: string): string {
  return [...num].map((c) => SUP_MAP[c] || c).join('')
}

function toSubscript(num: string): string {
  return [...num].map((c) => SUB_MAP[c] || c).join('')
}

/** 从 openIdx（必须是 '{'）读取配对花括号内容 */
function readBraceGroup(s: string, openIdx: number): { inner: string; end: number } | null {
  if (openIdx < 0 || openIdx >= s.length || s[openIdx] !== '{') return null
  let depth = 0
  for (let i = openIdx; i < s.length; i++) {
    const ch = s[i]
    if (ch === '{') depth++
    else if (ch === '}') {
      depth--
      if (depth === 0) return { inner: s.slice(openIdx + 1, i), end: i + 1 }
    }
  }
  return null
}

function skipWs(s: string, i: number): number {
  while (i < s.length && /\s/.test(s[i]!)) i++
  return i
}

/** 分子/分母展示：复杂式子加括号 */
function fracPlain(num: string, den: string): string {
  const n = num.trim()
  const d = den.trim()
  if (!n || !d) return `${n}/${d}`
  const wrapN = /[+\-×÷·/ ]/.test(n) && !(n.startsWith('(') && n.endsWith(')'))
  const wrapD = /[+\-×÷·/ ]/.test(d) && !(d.startsWith('(') && d.endsWith(')'))
  return `${wrapN ? `(${n})` : n}/${wrapD ? `(${d})` : d}`
}

/**
 * 替换一处 \frac{a}{b} 或 frac{a}{b}（支持分子分母内嵌套花括号，如 10^{12}）。
 * 找不到则返回原串。
 */
function replaceOneFracCommand(s: string): string {
  const patterns: RegExp[] = [/\\frac\s*/g, /\bfrac\s*/gi]
  for (const re of patterns) {
    re.lastIndex = 0
    const m = re.exec(s)
    if (!m) continue
    let pos = skipWs(s, m.index + m[0].length)
    const g1 = readBraceGroup(s, pos)
    if (!g1) continue
    pos = skipWs(s, g1.end)
    const g2 = readBraceGroup(s, pos)
    if (!g2) continue
    const replacement = fracPlain(latexToPlain(g1.inner), latexToPlain(g2.inner))
    return s.slice(0, m.index) + replacement + s.slice(g2.end)
  }
  return s
}

function replaceAllFracCommands(s: string): string {
  for (let i = 0; i < 16; i++) {
    const next = replaceOneFracCommand(s)
    if (next === s) break
    s = next
  }
  return s
}

/** \underbrace{33\cdots3}_{12} → 33…3（12个） */
function replaceUnderbrace(s: string): string {
  for (let n = 0; n < 8; n++) {
    const re = /\\underbrace\s*/g
    const m = re.exec(s)
    if (!m) break
    let pos = skipWs(s, m.index + m[0].length)
    const body = readBraceGroup(s, pos)
    if (!body) break
    pos = skipWs(s, body.end)
    if (s[pos] === '_') {
      pos = skipWs(s, pos + 1)
      const sub = readBraceGroup(s, pos)
      if (sub) {
        const text = `${latexToPlain(body.inner)}（${latexToPlain(sub.inner)}个）`
        s = s.slice(0, m.index) + text + s.slice(sub.end)
        continue
      }
    }
    const text = latexToPlain(body.inner)
    s = s.slice(0, m.index) + text + s.slice(body.end)
  }
  return s
}

/**
 * 模型常把分数写成裸 frac（无反斜杠、无花括号），例如：
 * - frac(10^12-1)^2 9  →  ((10^12-1)^2)/9
 * - frac 10^24 - 2 × 10^12 + 1 9  →  (10^24 - 2 × 10^12 + 1)/9
 */
function normalizeBrokenFrac(input: string): string {
  let s = replaceAllFracCommands(input)
  for (let i = 0; i < 6; i++) {
    const prev = s

    // frac(分子)^幂 分母   或  frac(分子) 分母
    s = s.replace(
      /\bfrac\s*\(([^)]+)\)\s*(\^\s*\{?-?\d+\}?)?\s*(?:\/|\s+)\s*([0-9]+(?:\.[0-9]+)?)/gi,
      (_, num: string, pow: string | undefined, den: string) => {
        const p = (pow || '').replace(/\s+/g, '').replace(/[{}]/g, '')
        const n = p ? `(${num.trim()})${p}` : num.trim()
        return fracPlain(n, den)
      },
    )

    // frac(分子)分母（紧贴、无空格）
    s = s.replace(/\bfrac\s*\(([^)]+)\)\s*([0-9]+(?:\.[0-9]+)?)/gi, (_, a: string, b: string) =>
      fracPlain(a, b),
    )

    // frac 整行表达式 + 末尾分母数字
    s = s.replace(
      /\bfrac\s+([^\n]+?)\s+(\d+(?:\.\d+)?)\s*$/gim,
      (_, num: string, den: string) => fracPlain(num, den),
    )

    s = s.replace(/\bfrac\s*\(\s*([^)/]+)\s*\/\s*([^)]+)\s*\)/gi, (_, a: string, b: string) =>
      fracPlain(a, b),
    )

    if (s === prev) break
  }
  s = s.replace(/\bfrac\b/gi, '')
  return s
}

/** 将 \(...\) / \[...\] 统一成 $...$ / $$...$$（模型常用前者） */
export function normalizeLatexDelimiters(input: string): string {
  if (!input) return ''
  return input
    .replace(/\\\[([\s\S]*?)\\\]/g, (_, body: string) => `$$${body}$$`)
    .replace(/\\\(([\s\S]*?)\\\)/g, (_, body: string) => `$${body}$`)
}

/** 是否像含公式（含反斜杠命令、幂次、裸 pi/sqrt/frac） */
export function looksLikeMath(input: string): boolean {
  if (!input) return false
  return (
    /\\[a-zA-Z]/.test(input) ||
    /\$\$|\$[^$\n]+\$/.test(input) ||
    /\^\s*\{?-?\d/.test(input) ||
    /\^[oO]/.test(input) ||
    /\bfrac\b/i.test(input) ||
    /\bunderbrace\b/i.test(input) ||
    /\bsqrt\b/i.test(input) ||
    /(^|[^a-zA-Z])pi([^a-zA-Z]|$)/i.test(input)
  )
}

/** 单段无 $ 包裹的 latex → 可读文本 */
export function latexToPlain(input: string): string {
  if (!input) return ''
  let s = String(input)

  // 若库里/接口里被双重转义成 \\pi，先压成 \pi
  if (/\\\\[a-zA-Z]/.test(s)) {
    s = s.replace(/\\\\([a-zA-Z]+)/g, '\\$1')
  }

  // 先处理 underbrace / 正确 \frac{…}{…}（支持 10^{12} 嵌套）
  s = replaceUnderbrace(s)
  s = normalizeBrokenFrac(s)

  s = s
    .replace(/\\times/g, '×')
    .replace(/\\div/g, '÷')
    // 必须先于 \\cdot，否则 \\cdots 会被拆成 ·s
    .replace(/\\cdots|\\ldots|\\dots/g, '…')
    .replace(/\\cdot/g, '·')
    .replace(/\\pm/g, '±')
    .replace(/\\leq/g, '≤')
    .replace(/\\geq/g, '≥')
    .replace(/\\neq/g, '≠')
    .replace(/\\approx/g, '≈')
    .replace(/\\Rightarrow/g, '⇒')
    .replace(/\\rightarrow/g, '→')
    .replace(/\\leftarrow/g, '←')
    .replace(/\\bigtriangleup|\\triangle/g, '△')
    .replace(/\\triangledown/g, '▽')
    .replace(/\\heartsuit/g, '♡')
    .replace(/\\diamondsuit/g, '◇')
    .replace(/\\clubsuit/g, '♣')
    .replace(/\\spadesuit/g, '♠')
    .replace(/\\blacksquare/g, '■')
    .replace(/\\square/g, '□')
    .replace(/\\bullet/g, '●')
    .replace(/\\circ/g, '○')
    .replace(/\\varstar|\\bigstar|\\star/g, '★')
    .replace(/\\ast/g, '∗')
    .replace(/\\oplus/g, '⊕')
    .replace(/\\otimes/g, '⊗')
    .replace(/\\infty/g, '∞')
    .replace(/\\angle/g, '∠')
    .replace(/\\degree/g, '°')
    .replace(/\\sqrt\s*\{([^{}]*)\}/g, (_, inner: string) => `√(${latexToPlain(inner.trim())})`)
    .replace(/\\sqrt\s*([a-zA-Z0-9]+)/g, '√$1')
    .replace(/\\pi\b/gi, 'π')
    .replace(/\\alpha\b/g, 'α')
    .replace(/\\beta\b/g, 'β')
    .replace(/\\gamma\b/g, 'γ')
    .replace(/\\theta\b/g, 'θ')
    .replace(/\\lambda\b/g, 'λ')
    .replace(/\\omega\b/g, 'ω')
    .replace(/\\Delta\b/g, 'Δ')
    .replace(/\\left\s*/g, '')
    .replace(/\\right\s*/g, '')
    .replace(/\\,/g, ' ')
    .replace(/\\;/g, ' ')
    .replace(/\\quad/g, '  ')
    .replace(/\\qquad/g, '    ')
    .replace(/\\text\s*\{([^{}]*)\}/g, '$1')
    .replace(/\\mathrm\s*\{([^{}]*)\}/g, '$1')
    .replace(/\\%/g, '%')
    .replace(/\\[()[\]]/g, '')
    // 先处理 ^\circ / ^o，再处理数字幂
    .replace(/\^\s*\{\\circ\}/g, '°')
    .replace(/\^\s*\{?\\circ\}?/g, '°')
    .replace(/\^\s*\{?[oO]\}?(?![a-zA-Z])/g, '°')
    .replace(/\^\{(-?\d+)\}/g, (_, n: string) => toSuperscript(n))
    .replace(/\^(-?\d+)/g, (_, n: string) => toSuperscript(n))
    .replace(/_\{(-?\d+)\}/g, (_, n: string) => toSubscript(n))
    .replace(/_(-?\d+)/g, (_, n: string) => toSubscript(n))
    // 残余命令去反斜杠；去掉粘在数字前的误残留 \
    .replace(/\\([a-zA-Z]+)/g, '$1')
    .replace(/\\(?=\d)/g, '')
    .replace(/[{}]/g, '')
    .replace(/\$\$/g, '')
    .replace(/\$/g, '')
    .replace(/\bsqrt\s*\(([^)]+)\)/gi, '√($1)')
    .replace(/\bsqrt\s*([0-9]+)/gi, '√$1')
    .replace(/\bsqrt2\b/gi, '√2')
    .replace(/(^|[^a-zA-Zπ])pi(?![a-zA-Z])/gi, '$1π')
    .replace(/\bunderbrace\b/gi, '')
    .replace(
      /\bfrac\s*\(([^)]+)\)\s*([⁰¹²³⁴⁵⁶⁷⁸⁹]+)?\s*([0-9]+)/gi,
      (_, a: string, pow: string | undefined, den: string) =>
        fracPlain(pow ? `(${a})${pow}` : a, den),
    )
    .replace(/\bfrac\b/gi, '')
    .replace(/[ \t]+/g, ' ')
    .replace(/ *\n */g, '\n')
    .trim()

  return s
}

/**
 * 给「非 $ 区段」中裸露的 LaTeX 加 $...$，便于 KaTeX 分段渲染。
 */
export function wrapBareLatex(input: string): string {
  if (!input) return ''
  const normalized = normalizeLatexDelimiters(input)

  const wrapFracInChunk = (chunk: string) => {
    let s = chunk
    for (let i = 0; i < 12; i++) {
      const re = /\\frac\s*/g
      const m = re.exec(s)
      if (!m) break
      // 已在 $...$ 内则跳过本次（简单判断：前一个非空白是 $）
      let k = m.index - 1
      while (k >= 0 && /\s/.test(s[k]!)) k--
      if (k >= 0 && s[k] === '$') {
        // 从本次匹配之后继续找：把已匹配段暂时改掉避免死循环
        s = s.slice(0, m.index) + '\u0000rac' + s.slice(m.index + 5)
        continue
      }
      let pos = skipWs(s, m.index + m[0].length)
      const g1 = readBraceGroup(s, pos)
      if (!g1) break
      pos = skipWs(s, g1.end)
      const g2 = readBraceGroup(s, pos)
      if (!g2) break
      const latex = s.slice(m.index, g2.end)
      s = `${s.slice(0, m.index)}$${latex}$${s.slice(g2.end)}`
    }
    return s.replace(/\u0000rac/g, '\\frac')
  }

  const wrapChunk = (chunk: string) =>
    wrapFracInChunk(chunk)
      .replace(/\\(?:text|mathrm)\s*\{([^{}]*)\}/g, (m) => `$${m}$`)
      .replace(
        /\\(?:times|div|cdot|pm|leq|geq|neq|approx|Rightarrow|rightarrow|leftarrow|triangle|bigtriangleup|heartsuit|diamondsuit|clubsuit|spadesuit|square|circ|bullet|varstar|bigstar|star|pi|alpha|beta|gamma|theta|lambda|omega|Delta|infty|angle|degree|cdots|ldots|dots)\b/gi,
        (m) => `$${m}$`,
      )

  return normalized
    .split(MATH_SPLIT_RE)
    .map((part) => (part.startsWith('$') ? part : wrapChunk(part)))
    .join('')
}

/** 学生作答 / 通用展示：整理换行 + 转成可读公式（小程序主路径） */
export function formatAnswerDisplay(input: string | null | undefined): string {
  if (!input) return ''
  let s = String(input).replace(/\r\n/g, '\n').trim()
  // S: … C: … 拆成两行
  s = s.replace(/\s*([SC])\s*[:：]\s*/g, (_, k: string) => `\n${k}: `).trim()

  return s
    .split('\n')
    .map((line) => {
      const t = line.trimEnd()
      if (!t) return ''
      if (!looksLikeMath(t) && !/\\/.test(t)) return t
      // 整行转可读，避免残留 \pi \cdot \text
      return latexToPlain(wrapBareLatex(t).replace(/\$\$?/g, ''))
    })
    .join('\n')
    .replace(/\n{3,}/g, '\n\n')
    .trim()
}

export type MathSegment = {
  type: 'text' | 'math'
  value: string
  latex?: string
  display?: boolean
}

/** 切成正文 / 公式段（H5 分段用；小程序优先走 formatAnswerDisplay） */
export function splitMathSegments(input: string | null | undefined): MathSegment[] {
  if (!input) return []
  // 小程序友好：有公式痕迹时直接整段可读化，避免漏网的 \ 命令
  if (looksLikeMath(String(input)) || /\\/.test(String(input))) {
    const plain = formatAnswerDisplay(input)
    if (!plain) return []
    // 按行拆，公式行用 math 样式突出
    return plain.split('\n').flatMap((line, idx, arr) => {
      const segs: MathSegment[] = []
      if (looksLikeMath(line) || /[π²²³×÷·≈°]/.test(line) || /^[SC]:/.test(line)) {
        segs.push({ type: 'math', value: line, display: false })
      } else {
        segs.push({ type: 'text', value: line })
      }
      if (idx < arr.length - 1) segs.push({ type: 'text', value: '\n' })
      return segs
    })
  }

  const prepared = wrapBareLatex(String(input))
  return prepared
    .split(MATH_SPLIT_RE)
    .filter((p) => p.length > 0)
    .map((part) => {
      if (part.startsWith('$$') && part.endsWith('$$')) {
        const latex = part.slice(2, -2)
        return { type: 'math' as const, value: latexToPlain(latex), latex, display: true }
      }
      if (part.startsWith('$') && part.endsWith('$')) {
        const latex = part.slice(1, -1)
        return { type: 'math' as const, value: latexToPlain(latex), latex, display: false }
      }
      return { type: 'text' as const, value: part }
    })
}

/** 整段 → 可读纯文本 */
export function mathToPlain(input: string | null | undefined): string {
  if (!input) return ''
  // 答案里常见 45^o / sqrt2 / 裸 frac，一律走可读化
  if (looksLikeMath(input) || /\\/.test(input) || /\^[oO]|\bsqrt|\bfrac/i.test(input))
    return formatAnswerDisplay(input)
  const segs = splitMathSegments(input)
  return segs
    .map((x) => x.value)
    .join('')
    .replace(/\s+\n/g, '\n')
    .trim()
}

/** 截断题干预览 */
export function previewStem(stem: string, max = 36): string {
  const p = mathToPlain(stem).replace(/\s+/g, ' ')
  return p.length <= max ? p : p.slice(0, max) + '…'
}

const SHAPE_CHARS = '△▽○●□■★☆◇♡♣♠'

export function extractInsertSymbols(stem?: string | null): string[] {
  const plain = mathToPlain(stem || '')
  const found: string[] = []
  for (const ch of plain) {
    if (SHAPE_CHARS.includes(ch) && !found.includes(ch)) found.push(ch)
  }
  if (found.length > 0) return found
  if (/比一比|图形|同样多|多\s*[（(]/.test(plain)) {
    return ['△', '○', '★', '□', '●']
  }
  return []
}
