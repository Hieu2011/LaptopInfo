import { useEffect, useState } from 'react'
import { Cpu, Gpu, Plug, ReceiptText } from 'lucide-react'
import { Area, AreaChart, CartesianGrid, Line, LineChart, XAxis, YAxis } from 'recharts'
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card'
import { ChartContainer, ChartLegend, ChartLegendContent, ChartTooltip, ChartTooltipContent, type ChartConfig } from '@/components/ui/chart'
import { Skeleton } from '@/components/ui/skeleton'
import { AppsAtCard } from '@/components/apps-card'
import { Notice } from '@/components/controls'
import { StatCard } from '@/components/stat-card'
import { ErrorBox, PageHeader, fmtNum } from '@/components/status'
import { useRpc } from '@/hooks/use-rpc'
import { fmtMoney } from '@/lib/format'
import { levelCpuTemp, levelGpuTemp } from '@/lib/thresholds'
import type { LivePoint, TodayInfo } from '@/lib/types'

const LIVE_MS = 2000
const LIVE_POINTS = 90 // 3 phút
const POWER_CONFIG = { wallW: { label: 'Điện từ ổ cắm (W)', color: 'var(--chart-1)' } } satisfies ChartConfig
const TEMP_CONFIG = { cpuC: { label: 'CPU (°C)', color: 'var(--chart-2)' }, gpuC: { label: 'GPU (°C)', color: 'var(--chart-3)' } } satisfies ChartConfig
const AXIS = { tickLine: false, axisLine: false, tickMargin: 8 } as const

// Bấm vào biểu đồ → mốc giờ dưới con trỏ
const pick = (onPick?: (s: string) => void) =>
  onPick && { onClick: (e: { activeLabel?: string | number }) => e.activeLabel !== undefined && onPick(String(e.activeLabel)), style: { cursor: 'pointer' } }

function PowerChart({ data, isLive, onPick }: { data: { time: string; wallW: number | null }[]; isLive: boolean; onPick?: (s: string) => void }) {
  return (
    <ChartContainer config={POWER_CONFIG} className="h-52 w-full">
      <AreaChart data={data} margin={{ left: 0, right: 12, top: 8 }} {...pick(onPick)}>
        <CartesianGrid vertical={false} />
        <XAxis dataKey="time" {...AXIS} minTickGap={48} />
        <YAxis {...AXIS} width={44} domain={[0, 'auto']} tickFormatter={(v: number) => `${v} W`} />
        <ChartTooltip isAnimationActive={false} content={<ChartTooltipContent labelFormatter={(_, p) => String(p[0]?.payload?.time ?? '')} />} />
        <Area dataKey="wallW" type="monotone" stroke="var(--color-wallW)" fill="var(--color-wallW)" fillOpacity={0.12} strokeWidth={2} isAnimationActive={false} dot={false} connectNulls={isLive} />
      </AreaChart>
    </ChartContainer>
  )
}

function TempChart({ data, onPick }: { data: { time: string; cpuC: number | null; gpuC: number | null }[]; onPick?: (s: string) => void }) {
  const boolGpu = data.some((d) => d.gpuC !== null) // card ngủ cả buổi → chỉ còn 1 đường, bỏ chú thích
  return (
    <ChartContainer config={TEMP_CONFIG} className="h-52 w-full">
      <LineChart data={data} margin={{ left: 0, right: 12, top: 8 }} {...pick(onPick)}>
        <CartesianGrid vertical={false} />
        <XAxis dataKey="time" {...AXIS} minTickGap={48} />
        <YAxis {...AXIS} width={44} domain={[20, 100]} ticks={[20, 40, 60, 80, 100]} tickFormatter={(v: number) => `${v}°`} />
        <ChartTooltip isAnimationActive={false} content={<ChartTooltipContent labelFormatter={(_, p) => String(p[0]?.payload?.time ?? '')} />} />
        {boolGpu && <ChartLegend content={<ChartLegendContent />} />}
        <Line dataKey="cpuC" type="monotone" stroke="var(--color-cpuC)" strokeWidth={2} dot={false} isAnimationActive={false} />
        {boolGpu && <Line dataKey="gpuC" type="monotone" stroke="var(--color-gpuC)" strokeWidth={2} dot={false} isAnimationActive={false} />}
      </LineChart>
    </ChartContainer>
  )
}

const GPU_TEXT = { off: 'Đã ngắt (Eco)', sleep: 'Đang ngủ', on: 'Đang chạy' } as const

export function RealtimePage() {
  const { data: p, error } = useRpc<LivePoint>('live.get', LIVE_MS)
  const { data: t } = useRpc<TodayInfo>('live.today', 60_000)
  const [lstLive, setLive] = useState<LivePoint[]>([])
  const [strPicked, setPicked] = useState<string | null>(null)

  useEffect(() => {
    if (p) setLive((lst) => [...lst.slice(1 - LIVE_POINTS), p])
  }, [p])

  if (error && !p) return <ErrorBox message={error} />
  if (!p) return <Skeleton className="h-96 rounded-xl" />

  return (
    <div className="space-y-6">
      <PageHeader title="Nhiệt & điện" description="Số W là ước tính, lệch khoảng 10–15%, chưa gồm màn hình rời" />
      {t && !t.agentRunning && <Notice level="warning">Phần chạy nền chưa bật nên không ghi được số liệu cả ngày.</Notice>}

      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <StatCard icon={<Plug className="size-4" />} title={p.ac ? 'Từ ổ cắm' : 'Từ pin'} value={fmtNum(p.ac ? p.wallW : p.dischargeW)} unit="W" level="good" levelText={p.ac ? 'Cắm điện' : 'Chạy pin'}>
          <p className="text-xs text-muted-foreground">CPU {fmtNum(p.cpuW)} · GPU {fmtNum(p.gpuW ?? 0)} · còn lại {fmtNum(p.restW)}{p.chargeW > 0 && ` · sạc pin ${fmtNum(p.chargeW)}`} W</p>
        </StatCard>
        <StatCard icon={<Cpu className="size-4" />} title="CPU" value={fmtNum(p.cpuC)} unit="°C" level={levelCpuTemp(p.cpuC, p.dgpu === 'on')}>
          <p className="text-xs text-muted-foreground">Tải {fmtNum(p.cpuLoad)}% · {fmtNum(p.cpuW, 1)} W</p>
        </StatCard>
        <StatCard icon={<Gpu className="size-4" />} title="Card rời" value={fmtNum(p.gpuC)} unit={p.gpuC === null ? undefined : '°C'} level={p.gpuC === null ? 'good' : levelGpuTemp(p.gpuC)} levelText={p.gpuC === null ? GPU_TEXT[p.dgpu] : undefined}>
          <p className="text-xs text-muted-foreground">{GPU_TEXT[p.dgpu]}{p.gpuW !== null && ` · ${fmtNum(p.gpuW, 1)} W`}</p>
        </StatCard>
        <StatCard icon={<ReceiptText className="size-4" />} title="Tiền điện hôm nay" value={t ? fmtNum(t.cost) : '—'} unit="đ" level="good" levelText={`${fmtNum(t?.hours, 1)} giờ`}>
          <p className="text-xs text-muted-foreground">{fmtNum(t?.kwh, 2)} kWh{t && ` · ở nhà ${fmtMoney(t.cost - t.workCost)}`}{t && !t.restLearned && ' · chạy pin vài phút để app đo chuẩn hơn'}</p>
        </StatCard>
      </div>

      <div className="grid gap-4 xl:grid-cols-2">
        <Card>
          <CardHeader><CardTitle>Công suất 3 phút gần nhất</CardTitle><CardDescription>Cập nhật mỗi 2 giây khi mở trang này</CardDescription></CardHeader>
          <CardContent><PowerChart data={lstLive} isLive /></CardContent>
        </Card>
        <Card>
          <CardHeader><CardTitle>Nhiệt CPU và card rời 3 phút gần nhất</CardTitle><CardDescription>Làm việc nên dưới 70°C, chơi game dưới 90°C</CardDescription></CardHeader>
          <CardContent><TempChart data={lstLive} /></CardContent>
        </Card>
        <Card>
          <CardHeader><CardTitle>Công suất hôm nay</CardTitle><CardDescription>Trung bình mỗi 5 phút · khoảng trống là lúc máy tắt hoặc ngủ</CardDescription></CardHeader>
          <CardContent>{t && t.points.length > 1 ? <PowerChart data={t.points} isLive={false} onPick={setPicked} /> : <Empty />}</CardContent>
        </Card>
        <Card>
          <CardHeader><CardTitle>Nhiệt CPU và card rời hôm nay</CardTitle><CardDescription>Trung bình mỗi 5 phút</CardDescription></CardHeader>
          <CardContent>{t && t.points.length > 1 ? <TempChart data={t.points} onPick={setPicked} /> : <Empty />}</CardContent>
        </Card>
      </div>
      {t && t.points.length > 1 && <AppsAtCard times={t.points.filter((d) => d.wallW !== null).map((d) => d.time)} picked={strPicked} onPick={setPicked} />}
      {t && <p className="text-xs text-muted-foreground">Tiền hôm nay {fmtMoney(t.cost)} tính theo bậc giá chọn ở trang Báo cáo tiền điện.</p>}
    </div>
  )
}

const Empty = () => <p className="py-16 text-center text-sm text-muted-foreground">Chưa đủ số liệu hôm nay. Chờ khoảng 10 phút.</p>
