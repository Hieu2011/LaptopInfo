import { fmtNum } from '@/components/status'

/** yyyy-MM-dd → dd/MM hoặc dd/MM/yyyy */
export const fmtDay = (s: string | null | undefined, boolYear = false) =>
  s && s.length >= 10 ? `${s.slice(8, 10)}/${s.slice(5, 7)}${boolYear ? `/${s.slice(0, 4)}` : ''}` : '—'

export const fmtMoney = (n: number | null | undefined) => (n === null || n === undefined ? '—' : `${fmtNum(Math.round(n))} đ`)

export function fmtBytes(n: number): string {
  if (n >= 1024 ** 3) return `${fmtNum(n / 1024 ** 3, 2)} GB`
  if (n >= 1024 ** 2) return `${fmtNum(n / 1024 ** 2)} MB`
  return `${fmtNum(n / 1024)} KB`
}

export const fmtMB = (n: number) => (n >= 1024 ? `${fmtNum(n / 1024, 1)} GB` : `${fmtNum(n)} MB`)
export const fmtCpu = (n: number | null) => `${fmtNum(n, 1)}%`
