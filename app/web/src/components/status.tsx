import type { ReactNode } from 'react'
import { CircleAlert, CircleCheck, CircleHelp, OctagonAlert } from 'lucide-react'
import { cn } from '@/lib/utils'
import { LEVEL_COLOR, LEVEL_TEXT, type Level } from '@/lib/thresholds'

const LEVEL_ICON = { good: CircleCheck, warning: CircleAlert, critical: OctagonAlert, unknown: CircleHelp } as const

/** Badge trạng thái: luôn có icon + chữ, không chỉ dựa vào màu */
export function StatusBadge({ level, text }: { level: Level; text?: string }) {
  const Icon = LEVEL_ICON[level]
  return (
    <span
      className="inline-flex items-center gap-1 rounded-full border px-2 py-0.5 text-xs font-medium"
      style={{ color: LEVEL_COLOR[level], borderColor: `color-mix(in oklab, ${LEVEL_COLOR[level]} 35%, transparent)`, background: `color-mix(in oklab, ${LEVEL_COLOR[level]} 10%, transparent)` }}
    >
      <Icon className="size-3.5" aria-hidden />
      {text ?? LEVEL_TEXT[level]}
    </span>
  )
}

/** Thanh đo 0–100, màu theo mức */
export function Meter({ value, level, className }: { value: number; level: Level; className?: string }) {
  const dblWidth = Math.max(0, Math.min(100, value))
  return (
    <div className={cn('h-1.5 w-full overflow-hidden rounded-full bg-muted', className)} role="meter" aria-valuenow={value} aria-valuemin={0} aria-valuemax={100}>
      <div className="h-full rounded-full transition-[width] duration-500" style={{ width: `${dblWidth}%`, background: LEVEL_COLOR[level] }} />
    </div>
  )
}

export function PageHeader({ title, description, action }: { title: string; description?: string; action?: ReactNode }) {
  return (
    <div className="flex flex-wrap items-end justify-between gap-3">
      <div>
        <h1 className="text-2xl font-semibold tracking-tight">{title}</h1>
        {description && <p className="mt-1 text-sm text-muted-foreground">{description}</p>}
      </div>
      {action}
    </div>
  )
}

export function ErrorBox({ message }: { message: string }) {
  return (
    <div className="rounded-lg border border-[var(--color-critical)]/40 bg-[var(--color-critical)]/10 px-4 py-3 text-sm">
      Không đọc được dữ liệu: {message}
    </div>
  )
}

export const fmtNum = (n: number | null | undefined, intDigits = 0) =>
  n === null || n === undefined ? '—' : n.toLocaleString('vi-VN', { maximumFractionDigits: intDigits, minimumFractionDigits: intDigits })
