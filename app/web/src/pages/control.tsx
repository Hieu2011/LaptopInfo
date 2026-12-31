import { useState } from 'react'
import { BatteryCharging, Gauge, Gpu, Keyboard, Loader2, Monitor } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card'
import { Skeleton } from '@/components/ui/skeleton'
import { Notice, Row, Segmented, Select, Toggle } from '@/components/controls'
import { FanCard } from '@/components/fan-card'
import { PresetCard } from '@/components/preset-card'
import { ErrorBox, PageHeader } from '@/components/status'
import { useRpc } from '@/hooks/use-rpc'
import { call } from '@/lib/bridge'
import type { ControlInfo, ModeSetting, Preset } from '@/lib/types'

const GPU_TIMEOUT_MS = 90_000
const TIMEOUT_OPTIONS = [0, 15, 30, 60, 300].map((v) => ({ value: v, label: v === 0 ? 'Luôn sáng' : v < 60 ? `${v} giây` : `${v / 60} phút` }))
const BOOST_OPTIONS = [
  { value: -1, label: 'Giữ như Windows đang để' },
  { value: 0, label: 'Tắt boost (mát nhất)' },
  { value: 3, label: 'Efficient Enabled (khuyên dùng)' },
  { value: 1, label: 'Enabled' },
  { value: 4, label: 'Efficient Aggressive' },
  { value: 2, label: 'Aggressive (nóng nhất)' },
]
const WINPOWER_OPTIONS = [
  { value: -1, label: 'Mặc định theo chế độ' },
  { value: 0, label: 'Tiết kiệm' },
  { value: 1, label: 'Cân bằng' },
  { value: 2, label: 'Hiệu năng cao' },
]
const AUTO_ECO_OPTIONS = ['Tắt', 'Rút sạc về Eco', 'Optimized'].map((label, value) => ({ value, label }))
const AUTO_ECO_TEXT = [
  'Card giữ nguyên khi cắm hoặc rút sạc.',
  'Rút sạc 30 giây là ngắt card. Cắm lại vẫn giữ Eco.',
  'Rút sạc thì về Eco, cắm sạc thì bật card. Máy nóng hơn nếu cắm điện chỉ để làm việc.',
]
const GPU_LIMIT_OPTIONS = ['Theo hãng', 'Mát hơn', 'Tự chỉnh'].map((label, value) => ({ value, label }))
const GPU_WATT_OPTIONS = [50, 55, 60, 65, 70, 75].map((v) => ({ value: v, label: `${v} W` }))
const GPU_TEMP_OPTIONS = [75, 78, 80, 83, 87].map((v) => ({ value: v, label: `${v}°C` }))
const COLOR_OPTIONS = [
  { value: 11, label: 'Mặc định' },
  { value: 17, label: 'Eyecare (dịu mắt)' },
  { value: 13, label: 'Vivid (rực rỡ)' },
  { value: 25, label: 'Cinema (xem phim)' },
  { value: 22, label: 'Scenery (phong cảnh)' },
  { value: 21, label: 'Racing (đua xe)' },
  { value: 23, label: 'RTS (chiến thuật)' },
  { value: 24, label: 'FPS (bắn súng)' },
]
const EFFECT_OPTIONS = [
  { value: 0, label: 'Một màu' },
  { value: 1, label: 'Thở' },
  { value: 2, label: 'Đổi màu' },
  { value: 10, label: 'Nháy' },
]
const GPU_TEXT = { off: 'Card rời đã ngắt điện', sleep: 'Card rời đang ngủ', on: 'Card rời đang chạy' } as const

export function ControlPage() {
  const { data: c, error, refresh, setData } = useRpc<ControlInfo>('control.get', 5000)
  const [strBusy, setBusy] = useState<string | null>(null)
  const [objMsg, setMsg] = useState<{ level: 'good' | 'critical'; text: string } | null>(null)

  if (error && !c) return <ErrorBox message={error} />
  if (!c) return <Skeleton className="h-96 rounded-xl" />

  const run = (strKey: string, fn: () => Promise<string | null>) => {
    setBusy(strKey)
    setMsg(null)
    return fn()
      .then((strText) => {
        if (strText) setMsg({ level: 'good', text: strText })
        return true
      })
      .catch((objErr: Error) => {
        setMsg({ level: 'critical', text: objErr.message })
        refresh()
        return false
      })
      .finally(() => setBusy(null))
  }
  const set = (key: string, value: number, mode = 0) =>
    run(key, async () => {
      setData(await call<ControlInfo>('control.set', { key, value, mode }))
      return null
    })
  const takeover = (on: boolean) =>
    run('takeover', async () => {
      setData(await call<ControlInfo>('control.takeover', { on }))
      return on ? 'LaptopCare đang điều khiển máy. G-Helper vẫn còn cài, chỉ tắt tự chạy.' : 'Đã trả quyền lại cho G-Helper.'
    })
  const gpu = (eco: boolean) =>
    run('gpu', async () => {
      const strText = await call<string>('control.gpu', { eco }, GPU_TIMEOUT_MS)
      refresh()
      return strText
    })

  const preset = (p: Preset) =>
    run(`preset${p.slot}`, async () => {
      const strText = await call<string>('control.preset', { slot: p.slot }, GPU_TIMEOUT_MS)
      refresh()
      return strText
    })
  const editPreset = (strMethod: string, objParams: Record<string, unknown>) =>
    run('presetEdit', async () => {
      setData(await call<ControlInfo>(strMethod, objParams))
      return null
    })

  const boolOff = !c.canControl || strBusy !== null
  const arrHz = [...new Set([60, 144, ...c.screenHzList, c.hzAc, c.hzDc])].sort((a, b) => a - b).map((v) => ({ value: v, label: `${v} Hz` }))
  const strGpuNow = c.eco ? ' Card đang tắt, bật Standard là tự áp.' : c.gpuNowW === null ? '' : ` Card đang được chạy tới ${c.gpuNowW} W${c.gpuNowC === null ? '' : `, ngưỡng ${c.gpuNowC}°C`}.`

  return (
    <div className="space-y-6">
      <PageHeader title="Điều khiển máy" description={c.ac ? 'Đang cắm điện. Chế độ và đèn phím nhớ riêng cho lúc cắm điện và lúc chạy pin' : 'Đang chạy pin. Chế độ và đèn phím nhớ riêng cho lúc cắm điện và lúc chạy pin'} />

      {!c.supported && <Notice level="critical">Không mở được driver ASUS nên chỉ xem được số liệu.</Notice>}
      <Notice level={c.canControl ? 'good' : 'warning'}>
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div>
            <div className="font-medium">{c.canControl ? 'LaptopCare đang điều khiển máy' : c.enabled ? 'G-Helper vừa mở lại nên LaptopCare tạm dừng' : 'G-Helper đang điều khiển, trang này chỉ xem'}</div>
            <div className="text-xs text-muted-foreground">
              {c.canControl
                ? 'Muốn quay lại G-Helper thì bấm nút bên phải.'
                : !c.agentRunning
                  ? 'Phần chạy nền (icon khay) chưa bật nên chưa chuyển được. Đóng app rồi mở lại là tự bật.'
                  : 'Bấm nút bên phải: LaptopCare chép cài đặt của G-Helper, thoát G-Helper và tắt tự chạy. Không gỡ cài đặt.'}
            </div>
          </div>
          <div className="flex gap-2">
            {!c.canControl && (
              <Button disabled={!c.supported || !c.agentRunning || strBusy !== null} onClick={() => takeover(true)}>
                {strBusy === 'takeover' && <Loader2 className="animate-spin" />} Dùng LaptopCare
              </Button>
            )}
            {c.enabled && c.gHelperFound && (
              <Button variant="outline" disabled={strBusy !== null} onClick={() => takeover(false)}>Trả lại G-Helper</Button>
            )}
          </div>
        </div>
      </Notice>
      {objMsg && <Notice level={objMsg.level}>{objMsg.text}</Notice>}

      <div className="grid gap-4 lg:grid-cols-2">
        <PresetCard
          presets={c.presets}
          now={c.presetNow}
          hzOptions={arrHz}
          disabled={boolOff}
          busy={strBusy?.startsWith('preset') ? Number(strBusy.slice(6)) : null}
          onApply={preset}
          onSave={(p) => editPreset('control.presetSave', { ...p })}
          onDelete={(slot) => editPreset('control.presetDelete', { slot })}
        />

        <Card>
          <CardHeader>
            <CardTitle className="flex items-center gap-2"><Gauge className="size-4" /> Chế độ hiệu năng</CardTitle>
            <CardDescription>Silent khi gõ code, Balanced khi build nhiều hoặc chơi game. Turbo nóng và ồn, ít khi cần</CardDescription>
          </CardHeader>
          <CardContent>
            <Segmented label="Chế độ" value={c.mode} disabled={boolOff} onChange={(v) => set('mode', v)} options={c.modes.map((m) => ({ value: m.mode, label: m.name }))} />
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle className="flex items-center gap-2"><BatteryCharging className="size-4" /> Giới hạn sạc</CardTitle>
            <CardDescription>Máy TUF chỉ nhận 3 mức. Cắm điện cả ngày thì để 60%</CardDescription>
          </CardHeader>
          <CardContent className="space-y-1">
            <Segmented label="Giới hạn sạc" value={c.chargeLimit} disabled={boolOff} onChange={(v) => set('charge', v)} options={[60, 80, 100].map((v) => ({ value: v, label: `${v}%` }))} />
            <Row title="Sạc đầy 1 lần" hint="Trước khi mang máy đi xa. Đầy hoặc rút sạc là tự về mức trên">
              <Toggle label="Sạc đầy 1 lần" checked={c.chargeFull} disabled={boolOff} onChange={(v) => set('chargeFull', v ? 1 : 0)} />
            </Row>
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle className="flex items-center gap-2"><Gpu className="size-4" /> Card rời RTX 5060</CardTitle>
            <CardDescription>{GPU_TEXT[c.gpuPower]}{c.gpuProblem > 0 && c.gpuPower !== 'off' ? ` · mã lỗi ${c.gpuProblem}` : ''}</CardDescription>
          </CardHeader>
          <CardContent className="space-y-2">
            <Segmented
              label="Card rời"
              value={c.eco === null ? null : c.eco ? 1 : 0}
              disabled={boolOff || c.gpuBlock !== null}
              onChange={(v) => gpu(v === 1)}
              options={[{ value: 1, label: 'Eco (tắt card)' }, { value: 0, label: 'Standard (bật card)' }]}
            />
            {strBusy === 'gpu' ? (
              <p className="flex items-center gap-2 text-sm"><Loader2 className="size-4 animate-spin" /> Đang đổi, có thể tới 40 giây. Đừng tắt máy.</p>
            ) : (
              <p className="text-xs text-muted-foreground">{c.gpuBlock ?? 'Làm việc để Eco cho mát, chơi game thì bật Standard trước khi mở game.'}</p>
            )}
            <div className="space-y-2 py-2.5">
              <div className="text-sm font-medium">Tự đổi card theo sạc</div>
              <Segmented label="Tự đổi card theo sạc" value={c.autoEco} disabled={boolOff} onChange={(v) => set('autoEco', v)} options={AUTO_ECO_OPTIONS} />
              <p className="text-xs text-muted-foreground">{AUTO_ECO_TEXT[c.autoEco]}{c.autoEco > 0 && ' Áp từ lần cắm hoặc rút sạc sau.'}</p>
            </div>
            {c.gpuLimitOk && (
              <div className="space-y-2 py-2.5">
                <div className="text-sm font-medium">Giới hạn điện và nhiệt</div>
                <Segmented label="Giới hạn card rời" value={c.gpuLimit} disabled={boolOff} onChange={(v) => set('gpuLimit', v)} options={GPU_LIMIT_OPTIONS} />
                {c.gpuLimit === 2 && (
                  <div className="grid max-w-xs grid-cols-2 gap-2">
                    <Select label="Giới hạn W card rời" value={c.gpuLimitW} disabled={boolOff} onChange={(v) => set('gpuLimitW', v)} options={GPU_WATT_OPTIONS} />
                    <Select label="Giới hạn nhiệt card rời" value={c.gpuLimitC} disabled={boolOff} onChange={(v) => set('gpuLimitC', v)} options={GPU_TEMP_OPTIONS} />
                  </div>
                )}
                <p className="text-xs text-muted-foreground">
                  {['Đúng mức ASUS cài.', 'Khoảng 70 W, 80°C. Chơi game mát hơn, FPS có thể giảm nhẹ.', 'Chỉ hạ được, không vượt mức của hãng.'][c.gpuLimit]}{strGpuNow}
                </p>
              </div>
            )}
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle className="flex items-center gap-2"><Monitor className="size-4" /> Màn hình laptop</CardTitle>
            <CardDescription>60 Hz khi làm việc cho mát, 144 Hz khi chơi game</CardDescription>
          </CardHeader>
          <CardContent className="space-y-1">
            {c.screenHz === null ? (
              <p className="text-sm text-muted-foreground">Màn laptop đang tắt hoặc gập nắp.</p>
            ) : (
              <Segmented label="Tần số quét" value={c.screenHz} disabled={boolOff} onChange={(v) => set('screenHz', v)} options={c.screenHzList.map((v) => ({ value: v, label: `${v} Hz` }))} />
            )}
            <Row title="Tự đổi Hz theo nguồn điện" hint="Áp khi cắm, rút sạc hoặc mở nắp">
              <Toggle label="Tự đổi Hz theo nguồn điện" checked={c.hzAuto} disabled={boolOff} onChange={(v) => set('hzAuto', v ? 1 : 0)} />
            </Row>
            {c.hzAuto && (
              <div className="grid max-w-sm grid-cols-2 gap-3 pb-2.5 text-xs text-muted-foreground">
                <div className="space-y-1">Cắm sạc<Select label="Hz khi cắm sạc" value={c.hzAc} disabled={boolOff} onChange={(v) => set('hzAc', v)} options={arrHz} /></div>
                <div className="space-y-1">Dùng pin<Select label="Hz khi dùng pin" value={c.hzDc} disabled={boolOff} onChange={(v) => set('hzDc', v)} options={arrHz} /></div>
              </div>
            )}
            {c.colorOk && (
              <Row title="Kiểu màu" hint="Chỉ màn laptop, không đổi màn rời">
                <div className="w-48">
                  <Select label="Kiểu màu màn laptop" value={c.color} disabled={boolOff} onChange={(v) => set('color', v)} options={COLOR_OPTIONS} />
                </div>
              </Row>
            )}
            {c.overdrive !== null && (
              <Row title="Overdrive" hint="Giảm bóng mờ khi hình chuyển động nhanh">
                <Toggle label="Overdrive" checked={c.overdrive} disabled={boolOff || c.screenHz === null} onChange={(v) => set('overdrive', v ? 1 : 0)} />
              </Row>
            )}
          </CardContent>
        </Card>

        <FanCard canControl={c.canControl && strBusy === null} />

        <Card className="lg:col-span-2">
          <CardHeader>
            <CardTitle className="flex items-center gap-2"><Keyboard className="size-4" /> Bàn phím</CardTitle>
          </CardHeader>
          <CardContent className="grid gap-x-10 lg:grid-cols-2">
            <Row title="Độ sáng">
              <Segmented label="Độ sáng đèn phím" value={c.keyboard} disabled={boolOff} onChange={(v) => set('keyboard', v)} options={['Tắt', 'Thấp', 'Vừa', 'Sáng'].map((label, value) => ({ value, label }))} />
            </Row>
            <Row title="Tự tắt khi không gõ">
              <div className="w-36">
                <Select
                  label="Tự tắt khi không gõ"
                  value={c.keyboardTimeout}
                  disabled={boolOff}
                  onChange={(v) => set('keyboardTimeout', v)}
                  options={TIMEOUT_OPTIONS.some((o) => o.value === c.keyboardTimeout) ? TIMEOUT_OPTIONS : [...TIMEOUT_OPTIONS, { value: c.keyboardTimeout, label: `${c.keyboardTimeout} giây` }]}
                />
              </div>
            </Row>
            <Row title="Hiệu ứng và màu">
              <div className="flex items-center gap-2">
                <Segmented label="Hiệu ứng" value={c.keyboardEffect} disabled={boolOff} onChange={(v) => set('keyboardEffect', v)} options={EFFECT_OPTIONS} />
                <ColorPicker key={c.keyboardColor} color={c.keyboardColor} disabled={boolOff || c.keyboardEffect === 2} onChange={(v) => set('keyboardColor', v)} />
              </div>
            </Row>
            <Row title="Đèn khi không dùng máy" hint="Đèn phím lúc khởi động, ngủ và tắt máy">
              <div className="flex flex-wrap gap-4 text-sm">
                {([['kbdBoot', 'Khởi động', c.kbdBoot], ['kbdSleep', 'Ngủ', c.kbdSleep], ['kbdShutdown', 'Tắt máy', c.kbdShutdown]] as const).map(([strKey, strLabel, boolOn]) => (
                  <label key={strKey} className="flex items-center gap-2">
                    <input type="checkbox" checked={boolOn} disabled={boolOff} onChange={(e) => set(strKey, e.target.checked ? 1 : 0)} className="size-4 accent-[var(--chart-1)] disabled:opacity-60" /> {strLabel}
                  </label>
                ))}
              </div>
            </Row>
            <Row title="Fn Lock" hint={c.fnLockOk ? 'Bật: F1–F12 chạy trực tiếp, giữ Fn mới ra phím chức năng' : 'Máy này không nhận lệnh đổi Fn Lock nên app không bật/tắt được'}>
              <Toggle label="Fn Lock" checked={c.fnLock} disabled={boolOff || !c.fnLockOk} onChange={(v) => set('fnLock', v ? 1 : 0)} />
            </Row>
          </CardContent>
        </Card>

        <Card className="lg:col-span-2">
          <CardHeader>
            <CardTitle>Tinh chỉnh từng chế độ</CardTitle>
            <CardDescription>Không cần đụng nếu máy đang ổn. Giới hạn W để 0 là theo mặc định của hãng, app chỉ cho đặt {c.minWatt}–{c.maxWatt} W</CardDescription>
          </CardHeader>
          <CardContent className="overflow-x-auto">
            <table className="w-full min-w-[640px] text-sm [&_td]:py-2 [&_td]:pr-3 [&_th]:pr-3 [&_th]:pb-1">
              <thead className="text-left text-xs text-muted-foreground">
                <tr>
                  <th className="font-medium">Chế độ</th>
                  <th className="font-medium">CPU boost</th>
                  <th className="font-medium">Power mode Windows</th>
                  <th className="font-medium">Giới hạn CPU</th>
                </tr>
              </thead>
              <tbody>
                {c.modes.map((m) => (
                  <tr key={m.mode} className="border-t">
                    <td className="font-medium">{m.name}{m.mode === c.mode && <span className="ml-2 text-xs font-normal text-muted-foreground">đang dùng</span>}</td>
                    <td><Select label={`CPU boost ${m.name}`} value={m.boost} disabled={boolOff} options={BOOST_OPTIONS} onChange={(v) => set('boost', v, m.mode)} /></td>
                    <td><Select label={`Power mode ${m.name}`} value={m.winPower} disabled={boolOff} options={WINPOWER_OPTIONS} onChange={(v) => set('winpower', v, m.mode)} /></td>
                    <td><WattInput key={m.watt} mode={m} min={c.minWatt} max={c.maxWatt} disabled={boolOff} onSave={(v) => set('watt', v, m.mode)} /></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </CardContent>
        </Card>
      </div>
    </div>
  )
}

// Chỉ gửi khi đóng bảng màu, không gửi liên tục lúc đang kéo
function ColorPicker({ color, disabled, onChange }: { color: string; disabled: boolean; onChange: (v: number) => void }) {
  const [strColor, setColor] = useState(color)
  return (
    <input
      type="color"
      aria-label="Màu đèn phím"
      value={strColor}
      disabled={disabled}
      onChange={(e) => setColor(e.target.value)}
      onBlur={() => strColor !== color && onChange(parseInt(strColor.slice(1), 16))}
      className="h-8 w-10 cursor-pointer rounded-lg border border-input bg-transparent p-1 disabled:cursor-not-allowed disabled:opacity-60"
    />
  )
}

function WattInput({ mode, min, max, disabled, onSave }: { mode: ModeSetting; min: number; max: number; disabled: boolean; onSave: (v: number) => void }) {
  const [strValue, setValue] = useState(String(mode.watt))
  const intValue = Number(strValue)
  const boolValid = strValue !== '' && Number.isInteger(intValue) && (intValue === 0 || (intValue >= min && intValue <= max))
  return (
    <div className="flex items-center gap-2">
      <input
        type="number"
        aria-label={`Giới hạn W ${mode.name}`}
        aria-invalid={!boolValid}
        value={strValue}
        disabled={disabled}
        min={0}
        max={max}
        onChange={(e) => setValue(e.target.value)}
        className="h-8 w-20 rounded-lg border border-input bg-card px-2 text-sm tabular-nums aria-invalid:border-[var(--color-critical)] disabled:opacity-60"
      />
      <span className="text-muted-foreground">W</span>
      {boolValid && intValue !== mode.watt && <Button size="sm" disabled={disabled} onClick={() => onSave(intValue)}>Lưu</Button>}
    </div>
  )
}
