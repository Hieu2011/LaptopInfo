// Ngưỡng theo PLAN.md mục 6

export type Level = 'good' | 'warning' | 'critical' | 'unknown'

export function levelCpuTemp(intTemp: number | null, boolGaming: boolean): Level {
  if (intTemp === null) return 'unknown'
  if (boolGaming) return intTemp < 80 ? 'good' : intTemp < 90 ? 'warning' : 'critical'
  return intTemp <= 55 ? 'good' : intTemp <= 70 ? 'warning' : 'critical'
}

export function levelGpuTemp(intTemp: number | null): Level {
  if (intTemp === null) return 'unknown'
  return intTemp < 75 ? 'good' : intTemp <= 85 ? 'warning' : 'critical'
}

export function levelBatteryHealth(dblHealth: number | null): Level {
  if (dblHealth === null) return 'unknown'
  return dblHealth > 80 ? 'good' : dblHealth >= 60 ? 'warning' : 'critical'
}

/** Đang cắm điện mà pin vượt giới hạn (lọt sạc) */
export function levelCharge(dblPercent: number | null, intLimit: number | null, boolPlugged: boolean): Level {
  if (dblPercent === null) return 'unknown'
  if (!boolPlugged) return 'good'
  const intCap = intLimit ?? 60
  return dblPercent <= intCap + 2 ? 'good' : dblPercent <= 70 ? 'warning' : 'critical'
}

export function levelDiskFree(dblFreePercent: number): Level {
  return dblFreePercent > 20 ? 'good' : dblFreePercent >= 15 ? 'warning' : 'critical'
}

/** % tuổi thọ ghi đã dùng; có lỗi đọc/ghi hoặc ổ tự báo nguy → đỏ luôn */
export function levelSsd(intUsed: number | null, boolBad: boolean): Level {
  if (boolBad) return 'critical'
  if (intUsed === null) return 'unknown'
  return intUsed < 70 ? 'good' : intUsed < 90 ? 'warning' : 'critical'
}

export function levelRam(dblUsedPercent: number): Level {
  return dblUsedPercent < 75 ? 'good' : dblUsedPercent < 90 ? 'warning' : 'critical'
}

export const LEVEL_TEXT: Record<Level, string> = {
  good: 'Tốt',
  warning: 'Chú ý',
  critical: 'Cần xử lý',
  unknown: 'Không rõ',
}

export const LEVEL_COLOR: Record<Level, string> = {
  good: 'var(--color-good)',
  warning: 'var(--color-warning)',
  critical: 'var(--color-critical)',
  unknown: 'var(--muted-foreground)',
}
