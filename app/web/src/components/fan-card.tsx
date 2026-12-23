import { useRef, useState } from 'react'
import { Fan, Loader2 } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card'
import { Skeleton } from '@/components/ui/skeleton'
import { Notice, Segmented } from '@/components/controls'
import { useRpc } from '@/hooks/use-rpc'
import { call } from '@/lib/bridge'
import type { FanInfo } from '@/lib/types'

const LIVE_MS = 3000
const FACTORY = 0
const CUSTOM = 2
const KIND_OPTIONS = [
  { value: FACTORY, label: 'Theo hãng' },
  { value: 1, label: 'Mát hơn' },
  { value: CUSTOM, label: 'Tự chỉnh' },
]
const KIND_HINT = [
  'Quạt chạy đúng như ASUS cài sẵn. Êm nhất và ít mòn quạt nhất.',
  'Quạt quay sớm và luôn mạnh hơn hãng. Mát hơn nhưng ồn, hút bụi nhiều hơn.',
  'Kéo từng điểm lên hoặc xuống, xong bấm Lưu và áp dụng. Vùng xám là mức thấp nhất được phép.',
]
const rpm = (v: number | null) => (v === null ? '—' : v === 0 ? 'đứng yên' : `${v.toLocaleString('vi-VN')} vòng/phút`)

interface Draft {
  mode: number
  cpu: number[]
  gpu: number[]
}

export function FanCard({ canControl }: { canControl: boolean }) {
  const { data: f, error, setData } = useRpc<FanInfo>('fan.get', LIVE_MS)
  const [intPicked, setPicked] = useState<number | null>(null)
  const [boolGpu, setGpu] = useState(false)
  const [objDraft, setDraft] = useState<Draft | null>(null)
  const [boolBusy, setBusy] = useState(false)
  const [strError, setError] = useState<string | null>(null)
  const [strOk, setOk] = useState<string | null>(null)

  if (!f) return error ? <Notice level="critical">{error}</Notice> : <Skeleton className="h-80 rounded-xl lg:col-span-2" />

  const intMode = objDraft?.mode ?? intPicked ?? f.mode
  const m = f.modes.find((x) => x.mode === intMode)
  const boolOff = !canControl || !f.canControl || boolBusy

  const run = (method: string, params: Record<string, unknown>, strDone: string) => {
    setBusy(true)
    setError(null)
    setOk(null)
    call<FanInfo>(method, params)
      .then((obj) => {
        setData(obj)
        setDraft(null)
        setOk(strDone)
      })
      .catch((objErr: Error) => setError(objErr.message))
      .finally(() => setBusy(false))
  }

  const strWhen = intMode === f.mode ? 'Đã áp dụng.' : `Đã lưu, sẽ dùng khi chuyển sang ${m?.name ?? ''}.`
  const intKind = objDraft ? CUSTOM : (m?.kind ?? FACTORY)
  const strFan = boolGpu ? 'gpu' : 'cpu'
  const objLine = m?.[strFan]
  const arrDuty = !objLine ? [] : objDraft ? objDraft[strFan] : intKind === CUSTOM ? objLine.custom : intKind === FACTORY ? objLine.factory : objLine.cooler

  const pickKind = (v: number) => {
    if (!m) return
    setOk(null)
    setError(null)
    if (v === CUSTOM) setDraft({ mode: intMode, cpu: m.cpu.custom, gpu: m.gpu.custom })
    else if (objDraft && v === m.kind) setDraft(null)
    else run('fan.kind', { mode: intMode, kind: v }, strWhen)
  }
  // Kéo 1 điểm thì các điểm kế bên đi theo: nóng hơn không bao giờ chậm hơn
  const move = (i: number, intValue: number) => {
    if (!m || !objLine) return
    const v = Math.min(100, Math.max(objLine.min[i], Math.round(intValue)))
    const arr = arrDuty.map((d, j) => (j === i ? v : j < i ? Math.min(d, v) : Math.max(d, v)))
    setOk(null)
    setDraft({ mode: intMode, cpu: objDraft?.cpu ?? m.cpu.custom, gpu: objDraft?.gpu ?? m.gpu.custom, [strFan]: arr })
  }

  return (
    <Card className="lg:col-span-2">
      <CardHeader>
        <CardTitle className="flex items-center gap-2"><Fan className="size-4" /> Quạt</CardTitle>
        <CardDescription>
          CPU {f.cpuC ?? '—'}°C · quạt CPU {rpm(f.cpuRpm)} · quạt GPU {rpm(f.gpuRpm)}
        </CardDescription>
      </CardHeader>
      <CardContent className="space-y-4">
        {f.canControl && !f.guarded && <Notice level="warning">Phần chạy nền (icon khay) đang tắt nên quạt tạm chạy theo hãng. Mở lại phần chạy nền thì app tự áp dụng kiểu quạt anh đã chọn.</Notice>}
        {f.locked && (
          <Notice level="critical">
            <div className="flex flex-wrap items-center justify-between gap-3">
              <span>Có lúc máy nóng mà quạt không quay, app đã tự về quạt của hãng. Khi còn khoá thì giới hạn W cũng tạm không áp dụng.</span>
              <Button size="sm" variant="outline" disabled={boolOff} onClick={() => run('fan.unlock', {}, 'Đã mở khoá. Quạt vẫn đang theo hãng.')}>Cho chỉnh lại</Button>
            </div>
          </Notice>
        )}
        {!f.supported || !m || !objLine ? (
          <p className="text-sm text-muted-foreground">Không đọc được đường quạt trong BIOS nên app không cho chỉnh.</p>
        ) : (
          <>
            <div className="flex flex-wrap items-center gap-3">
              <Segmented
                label="Chỉnh quạt cho chế độ"
                value={intMode}
                disabled={boolBusy || objDraft !== null}
                onChange={(v) => { setPicked(v); setOk(null); setError(null) }}
                options={f.modes.map((x) => ({ value: x.mode, label: x.mode === f.mode ? `${x.name} (đang dùng)` : x.name }))}
              />
              <Segmented label="Kiểu quạt" value={intKind} disabled={boolOff || f.locked} onChange={pickKind} options={KIND_OPTIONS} />
            </div>
            <p className="text-xs text-muted-foreground">{KIND_HINT[intKind]}</p>

            <div className="flex flex-wrap items-center justify-between gap-3">
              <Segmented label="Xem quạt" value={boolGpu ? 1 : 0} onChange={(v) => setGpu(v === 1)} options={[{ value: 0, label: 'Quạt CPU' }, { value: 1, label: 'Quạt GPU' }]} />
              <div className="flex gap-4 text-xs text-muted-foreground">
                <span className="flex items-center gap-1.5"><span className="h-0.5 w-4 bg-[var(--chart-1)]" /> {KIND_OPTIONS[intKind].label}</span>
                {intKind !== FACTORY && <span className="flex items-center gap-1.5"><span className="w-4 border-t-2 border-dashed border-muted-foreground" /> Theo hãng</span>}
              </div>
            </div>
            <FanChart
              temps={f.temps}
              duty={arrDuty}
              factory={intKind === FACTORY ? null : objLine.factory}
              min={intKind === CUSTOM ? objLine.min : null}
              nowC={boolGpu ? f.gpuC : f.cpuC}
              nowLabel={boolGpu ? 'GPU' : 'CPU'}
              onMove={intKind === CUSTOM && !boolOff && !f.locked ? move : undefined}
            />

            {objDraft && (
              <div className="flex flex-wrap items-center gap-2">
                <Button disabled={boolOff} onClick={() => run('fan.save', { ...objDraft }, strWhen)}>
                  {boolBusy && <Loader2 className="animate-spin" />} Lưu và áp dụng
                </Button>
                <Button variant="outline" disabled={boolBusy} onClick={() => setDraft({ mode: intMode, cpu: m.cpu.factory, gpu: m.gpu.factory })}>Lấy lại số của hãng</Button>
                <Button variant="ghost" disabled={boolBusy} onClick={() => { setDraft(null); setError(null) }}>Bỏ thay đổi</Button>
                <span className="text-xs text-muted-foreground">Chưa gửi xuống máy, lưu chung cho cả 2 quạt.</span>
              </div>
            )}
            {boolBusy && !objDraft && <p className="flex items-center gap-2 text-sm"><Loader2 className="size-4 animate-spin" /> Đang gửi…</p>}
            {strError && <Notice level="critical">{strError}</Notice>}
            {strOk && <Notice level="good">{strOk}</Notice>}
          </>
        )}
      </CardContent>
    </Card>
  )
}

const W = 720, H = 260, L = 44, R = 20, T = 36, B = 28
const T_MIN = 35, T_MAX = 100
const px = (c: number) => L + ((c - T_MIN) / (T_MAX - T_MIN)) * (W - L - R)
const py = (d: number) => T + (1 - d / 100) * (H - T - B)

function FanChart({ temps, duty, factory, min, nowC, nowLabel, onMove }: {
  temps: number[]
  duty: number[]
  factory: number[] | null
  min: number[] | null
  nowC: number | null
  nowLabel: string
  onMove?: (i: number, v: number) => void
}) {
  const refSvg = useRef<SVGSVGElement>(null)
  const [intDrag, setDrag] = useState<number | null>(null)
  const line = (arr: number[]) => arr.map((d, i) => `${px(temps[i])},${py(d)}`).join(' ')

  const drag = (i: number, intClientY: number) => {
    const r = refSvg.current?.getBoundingClientRect()
    if (!r || !onMove) return
    const y = ((intClientY - r.top) / r.height) * H
    onMove(i, (1 - (y - T) / (H - T - B)) * 100)
  }
  const key = (i: number, strKey: string) => {
    const intStep = { ArrowUp: 1, ArrowRight: 1, ArrowDown: -1, ArrowLeft: -1, PageUp: 10, PageDown: -10 }[strKey]
    if (intStep) onMove?.(i, duty[i] + intStep)
    return intStep !== undefined
  }

  return (
    <svg ref={refSvg} viewBox={`0 0 ${W} ${H}`} className="w-full max-w-4xl text-xs select-none" role="group" aria-label="Đường quạt theo nhiệt độ">
      {[0, 25, 50, 75, 100].map((d) => (
        <g key={d}>
          <line x1={L} x2={W - R} y1={py(d)} y2={py(d)} className="stroke-border" />
          <text x={L - 8} y={py(d) + 4} textAnchor="end" className="fill-muted-foreground">{d}%</text>
        </g>
      ))}
      {temps.map((c) => <text key={c} x={px(c)} y={H - 8} textAnchor="middle" className="fill-muted-foreground">{c}°</text>)}
      {min && <polygon points={`${px(temps[0])},${py(0)} ${line(min)} ${px(temps[7])},${py(0)}`} className="fill-muted-foreground/15" />}
      {nowC !== null && nowC >= T_MIN && nowC <= T_MAX && (
        <g>
          <line x1={px(nowC)} x2={px(nowC)} y1={18} y2={H - B} stroke="var(--chart-2)" strokeWidth={1.5} />
          <text x={px(nowC)} y={12} textAnchor="middle" className="fill-foreground">{nowLabel} {nowC}°C</text>
        </g>
      )}
      {factory && <polyline points={line(factory)} fill="none" className="stroke-muted-foreground" strokeWidth={2} strokeDasharray="5 5" />}
      <polyline points={line(duty)} fill="none" stroke="var(--chart-1)" strokeWidth={2} strokeLinejoin="round" />
      {duty.map((d, i) => (
        <g
          key={temps[i]}
          role={onMove ? 'slider' : undefined}
          tabIndex={onMove ? 0 : undefined}
          aria-label={`Quạt ở ${temps[i]} độ C`}
          aria-orientation="vertical"
          aria-valuenow={d}
          aria-valuemin={min?.[i] ?? 0}
          aria-valuemax={100}
          aria-valuetext={`${d}%`}
          className={onMove ? 'group cursor-ns-resize touch-none outline-none' : undefined}
          onKeyDown={(e) => key(i, e.key) && e.preventDefault()}
          onPointerDown={(e) => { if (onMove) { e.currentTarget.setPointerCapture(e.pointerId); setDrag(i) } }}
          onPointerMove={(e) => intDrag === i && drag(i, e.clientY)}
          onPointerUp={() => setDrag(null)}
          onPointerCancel={() => setDrag(null)}
        >
          {onMove && <circle cx={px(temps[i])} cy={py(d)} r={16} fill="transparent" />}
          <circle cx={px(temps[i])} cy={py(d)} r={onMove ? 7 : 4} fill="var(--chart-1)" strokeWidth={2} className="stroke-card group-focus-visible:stroke-foreground" />
          <text x={px(temps[i])} y={py(d) - 13} textAnchor="middle" className="fill-foreground font-medium">{d}%</text>
        </g>
      ))}
    </svg>
  )
}
