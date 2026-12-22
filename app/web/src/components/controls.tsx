import type { ReactNode } from 'react'
import { CircleAlert, CircleCheck } from 'lucide-react'
import { cn } from '@/lib/utils'

interface Option {
  value: number
  label: string
  hint?: string
}

/** Nhóm nút chọn 1 */
export function Segmented({ label, value, options, disabled, onChange }: { label: string; value: number | null; options: Option[]; disabled?: boolean; onChange: (v: number) => void }) {
  return (
    <div role="radiogroup" aria-label={label} className="inline-flex flex-wrap gap-1 rounded-lg bg-muted p-1">
      {options.map((o) => (
        <button
          key={o.value}
          type="button"
          role="radio"
          aria-checked={o.value === value}
          title={o.hint}
          disabled={disabled}
          onClick={() => o.value !== value && onChange(o.value)}
          className={cn(
            'rounded-md px-3 py-1 text-sm transition-colors disabled:cursor-not-allowed disabled:opacity-60',
            o.value === value ? 'bg-[var(--chart-1)] font-medium text-white' : 'text-muted-foreground hover:text-foreground',
          )}
        >
          {o.label}
        </button>
      ))}
    </div>
  )
}

export function Toggle({ label, checked, disabled, onChange }: { label: string; checked: boolean; disabled?: boolean; onChange: (v: boolean) => void }) {
  return (
    <button
      type="button"
      role="switch"
      aria-checked={checked}
      aria-label={label}
      disabled={disabled}
      onClick={() => onChange(!checked)}
      className={cn('relative h-6 w-11 shrink-0 rounded-full transition-colors disabled:cursor-not-allowed disabled:opacity-60', checked ? 'bg-[var(--chart-1)]' : 'bg-input')}
    >
      <span className={cn('absolute top-0.5 left-0.5 size-5 rounded-full bg-white transition-transform', checked && 'translate-x-5')} />
    </button>
  )
}

export function Select({ label, value, options, disabled, onChange }: { label: string; value: number; options: Option[]; disabled?: boolean; onChange: (v: number) => void }) {
  return (
    <select
      aria-label={label}
      value={value}
      disabled={disabled}
      onChange={(e) => onChange(Number(e.target.value))}
      className="h-8 w-full rounded-lg border border-input bg-card px-2 text-sm disabled:cursor-not-allowed disabled:opacity-60"
    >
      {options.map((o) => (
        <option key={o.value} value={o.value} className="bg-card">{o.label}</option>
      ))}
    </select>
  )
}

/** 1 dòng cài đặt: tên + giải thích bên trái, nút bên phải */
export function Row({ title, hint, children }: { title: string; hint?: string; children: ReactNode }) {
  return (
    <div className="flex flex-wrap items-center justify-between gap-x-6 gap-y-2 py-2.5">
      <div className="min-w-0">
        <div className="text-sm font-medium">{title}</div>
        {hint && <div className="text-xs text-muted-foreground">{hint}</div>}
      </div>
      {children}
    </div>
  )
}

export function Notice({ level, children }: { level: 'good' | 'warning' | 'critical'; children: ReactNode }) {
  const strColor = `var(--color-${level})`
  const Icon = level === 'good' ? CircleCheck : CircleAlert
  return (
    <div role="status" className="flex items-start gap-2.5 rounded-lg border px-4 py-3 text-sm" style={{ borderColor: `color-mix(in oklab, ${strColor} 40%, transparent)`, background: `color-mix(in oklab, ${strColor} 8%, transparent)` }}>
      <Icon className="mt-0.5 size-4 shrink-0" style={{ color: strColor }} aria-hidden />
      <div className="min-w-0 flex-1">{children}</div>
    </div>
  )
}
