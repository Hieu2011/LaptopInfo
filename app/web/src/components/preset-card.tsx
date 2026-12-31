import { useState } from 'react'
import { Loader2, Pencil, Plus, Zap } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card'
import { Select } from '@/components/controls'
import { cn } from '@/lib/utils'
import type { Preset } from '@/lib/types'

const MAX_PRESET = 4
const MAX_NAME = 14
const MODE_OPTIONS = [{ value: 2, label: 'Silent' }, { value: 0, label: 'Balanced' }, { value: 1, label: 'Turbo' }]
const ECO_OPTIONS = [{ value: -1, label: 'Giữ nguyên' }, { value: 1, label: 'Eco (tắt card)' }, { value: 0, label: 'Standard (bật card)' }]
const LIMIT_OPTIONS = [{ value: -1, label: 'Giữ nguyên' }, { value: 0, label: 'Theo hãng' }, { value: 1, label: 'Mát hơn' }, { value: 2, label: 'Tự chỉnh' }]
const LIMIT_TEXT = ['card theo hãng', 'card mát hơn', 'card tự chỉnh']
const NEW_PRESET: Preset = { slot: -1, name: '', mode: 2, eco: -1, hz: 0, gpuLimit: -1 }

interface Props {
  presets: Preset[]
  /** slot đang khớp với máy, -1 = không có */
  now: number
  hzOptions: { value: number; label: string }[]
  disabled: boolean
  /** slot đang chuyển */
  busy: number | null
  onApply: (p: Preset) => void
  onSave: (p: Preset) => Promise<boolean>
  onDelete: (slot: number) => Promise<boolean>
}

const describe = (p: Preset) =>
  [
    MODE_OPTIONS.find((o) => o.value === p.mode)?.label,
    p.eco === 1 ? 'Eco' : p.eco === 0 ? 'Standard' : '',
    p.hz > 0 ? `${p.hz} Hz` : '',
    p.gpuLimit >= 0 && p.eco !== 1 ? LIMIT_TEXT[p.gpuLimit] : '',
  ].filter(Boolean).join(' · ')

export function PresetCard({ presets, now, hzOptions, disabled, busy, onApply, onSave, onDelete }: Props) {
  const [objEdit, setEdit] = useState<Preset | null>(null)
  const close = (boolOk: boolean) => boolOk && setEdit(null)

  return (
    <Card className="lg:col-span-2">
      <CardHeader>
        <CardTitle className="flex items-center gap-2"><Zap className="size-4" /> Chế độ nhanh</CardTitle>
        <CardDescription>Một nút đổi cùng lúc chế độ máy, card rời và màn laptop. Có cả ở icon khay</CardDescription>
      </CardHeader>
      <CardContent className="space-y-4">
        <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-4">
          {presets.map((p) => (
            <div key={p.slot} className={cn('flex items-stretch rounded-lg border', p.slot === now && 'border-[var(--chart-1)] bg-[color-mix(in_oklab,var(--chart-1)_12%,transparent)]')}>
              <button
                type="button"
                aria-pressed={p.slot === now}
                disabled={disabled}
                onClick={() => onApply(p)}
                className="min-w-0 flex-1 rounded-l-lg px-3 py-2.5 text-left transition-colors hover:bg-muted disabled:cursor-not-allowed disabled:opacity-60"
              >
                <span className="flex items-center gap-2 text-sm font-medium">
                  {p.name}
                  {busy === p.slot && <Loader2 className="size-3.5 animate-spin" />}
                  {p.slot === now && <span className="text-xs font-normal text-muted-foreground">đang dùng</span>}
                </span>
                <span className="block text-xs text-muted-foreground">{describe(p)}</span>
              </button>
              <button
                type="button"
                aria-label={`Sửa chế độ ${p.name}`}
                disabled={disabled}
                onClick={() => setEdit(p)}
                className="rounded-r-lg px-2.5 text-muted-foreground transition-colors hover:bg-muted hover:text-foreground disabled:cursor-not-allowed disabled:opacity-60"
              >
                <Pencil className="size-3.5" />
              </button>
            </div>
          ))}
          {presets.length < MAX_PRESET && (
            <button
              type="button"
              disabled={disabled}
              onClick={() => setEdit(NEW_PRESET)}
              className="flex items-center justify-center gap-2 rounded-lg border border-dashed px-3 py-2.5 text-sm text-muted-foreground transition-colors hover:bg-muted hover:text-foreground disabled:cursor-not-allowed disabled:opacity-60"
            >
              <Plus className="size-4" /> Thêm chế độ
            </button>
          )}
        </div>
        {objEdit && (
          <PresetForm
            key={objEdit.slot}
            preset={objEdit}
            hzOptions={hzOptions}
            disabled={disabled}
            onCancel={() => setEdit(null)}
            onSave={(p) => void onSave(p).then(close)}
            onDelete={() => void onDelete(objEdit.slot).then(close)}
          />
        )}
      </CardContent>
    </Card>
  )
}

interface FormProps {
  preset: Preset
  hzOptions: { value: number; label: string }[]
  disabled: boolean
  onCancel: () => void
  onSave: (p: Preset) => void
  onDelete: () => void
}

function PresetForm({ preset, hzOptions, disabled, onCancel, onSave, onDelete }: FormProps) {
  const [p, setP] = useState(preset)
  const strName = p.name.trim()
  return (
    <div className="space-y-3 rounded-lg border p-4">
      <div className="grid gap-3 text-xs text-muted-foreground sm:grid-cols-2 xl:grid-cols-5">
        <label className="space-y-1">
          Tên
          <input
            value={p.name}
            maxLength={MAX_NAME}
            disabled={disabled}
            autoFocus
            onChange={(e) => setP({ ...p, name: e.target.value })}
            className="h-8 w-full rounded-lg border border-input bg-card px-2 text-sm text-foreground disabled:opacity-60"
          />
        </label>
        <div className="space-y-1">Chế độ máy<Select label="Chế độ máy" value={p.mode} disabled={disabled} onChange={(mode) => setP({ ...p, mode })} options={MODE_OPTIONS} /></div>
        <div className="space-y-1">Card rời<Select label="Card rời" value={p.eco} disabled={disabled} onChange={(eco) => setP({ ...p, eco })} options={ECO_OPTIONS} /></div>
        <div className="space-y-1">Giới hạn card<Select label="Giới hạn card" value={p.gpuLimit} disabled={disabled || p.eco === 1} onChange={(gpuLimit) => setP({ ...p, gpuLimit })} options={LIMIT_OPTIONS} /></div>
        <div className="space-y-1">Màn laptop<Select label="Màn laptop" value={p.hz} disabled={disabled} onChange={(hz) => setP({ ...p, hz })} options={[{ value: 0, label: 'Giữ nguyên' }, ...hzOptions]} /></div>
      </div>
      <div className="flex flex-wrap gap-2">
        <Button size="sm" disabled={disabled || strName === ''} onClick={() => onSave({ ...p, name: strName })}>Lưu</Button>
        <Button size="sm" variant="outline" onClick={onCancel}>Huỷ</Button>
        {p.slot >= 0 && <Button size="sm" variant="ghost" className="ml-auto" disabled={disabled} onClick={onDelete}>Xoá chế độ này</Button>}
      </div>
    </div>
  )
}
