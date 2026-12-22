import { BatteryFull, CalendarClock, Gauge, Plug, RefreshCw, Repeat } from 'lucide-react'
import { CareChecklist } from '@/components/care-checklist'
import { CartesianGrid, Line, LineChart, ReferenceLine, XAxis, YAxis } from 'recharts'
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card'
import { ChartContainer, ChartTooltip, ChartTooltipContent, type ChartConfig } from '@/components/ui/chart'
import { Skeleton } from '@/components/ui/skeleton'
import { ErrorBox, Meter, PageHeader, StatusBadge, fmtNum } from '@/components/status'
import { useRpc } from '@/hooks/use-rpc'
import type { BatteryInfo } from '@/lib/types'
import { levelBatteryHealth } from '@/lib/thresholds'

const CHART_CONFIG = { healthPercent: { label: 'Độ khoẻ', color: 'var(--chart-1)' } } satisfies ChartConfig

const fmtDate = (s: string) => (s.length >= 10 ? `${s.slice(8, 10)}/${s.slice(5, 7)}` : s)

function MiniStat({ icon, label, value, hint }: { icon: React.ReactNode; label: string; value: string; hint?: string }) {
  return (
    <div className="rounded-xl border bg-card px-4 py-3">
      <div className="flex items-center gap-2 text-xs text-muted-foreground">{icon}{label}</div>
      <div className="mt-1 text-xl font-semibold tabular-nums">{value}</div>
      {hint && <div className="text-xs text-muted-foreground">{hint}</div>}
    </div>
  )
}

export function BatteryPage() {
  const { data: b, error, loading, refresh } = useRpc<BatteryInfo>('battery.get', 15000)

  if (error && !b) return <ErrorBox message={error} />
  if (!b) return <Skeleton className="h-96 rounded-xl" />

  const { live, report } = b
  const dblHealth = live.healthPercent
  const lvHealth = levelBatteryHealth(dblHealth)
  const dblWear = dblHealth === null ? null : Math.max(0, 100 - dblHealth)
  const lstHistory = report?.history ?? []
  const dblMin = Math.min(55, ...lstHistory.map((p) => p.healthPercent))
  const dblMax = Math.max(105, ...lstHistory.map((p) => p.healthPercent))
  // Đang sạc: W vào pin · chạy pin: W cả máy đang kéo
  const strFlowValue = live.chargeW ? `Sạc ${fmtNum(live.chargeW, 1)} W` : live.dischargeW ? `Xả ${fmtNum(live.dischargeW, 1)} W` : live.powerOnline ? 'Đang giữ' : 'Chạy pin'
  const strFlowHint = live.chargeW ? 'Cắm điện · công suất sạc vào pin' : live.dischargeW ? 'Chạy pin · tổng điện cả máy đang dùng' : live.powerOnline ? 'Cắm điện · pin chạm giới hạn, không sạc (0 W)' : 'Đang chạy pin'

  return (
    <div className="space-y-6">
      <PageHeader
        title="Pin"
        description={`Báo cáo Windows lúc ${report?.generatedAt ?? '—'} · thay pin khi độ khoẻ dưới 60%`}
        action={
          <button type="button" onClick={() => refresh(true)} className="inline-flex items-center gap-1.5 rounded-lg border px-3 py-1.5 text-sm text-muted-foreground hover:bg-accent hover:text-foreground">
            <RefreshCw className={loading ? 'size-3.5 animate-spin' : 'size-3.5'} /> Đọc lại báo cáo
          </button>
        }
      />

      <div className="grid gap-4 lg:grid-cols-3">
        <Card className="relative overflow-hidden">
          <div className="pointer-events-none absolute -right-16 -top-16 size-48 rounded-full bg-[#338ced]/10 blur-3xl" />
          <CardHeader>
            <CardDescription>Độ khoẻ pin</CardDescription>
            <div className="flex items-end gap-3">
              <span className="text-5xl font-semibold tabular-nums tracking-tight">{fmtNum(dblHealth, 1)}<span className="text-2xl text-muted-foreground">%</span></span>
              <div className="pb-2"><StatusBadge level={lvHealth} /></div>
            </div>
          </CardHeader>
          <CardContent className="space-y-3">
            <Meter value={Math.min(100, dblHealth ?? 0)} level={lvHealth} className="h-2" />
            <div className="grid grid-cols-2 gap-2 text-sm">
              <div><div className="text-xs text-muted-foreground">Độ chai</div><div className="font-medium tabular-nums">{fmtNum(dblWear, 1)}%</div></div>
              <div><div className="text-xs text-muted-foreground">Dự kiến thay</div><div className="font-medium">{b.replaceEstimate ?? '—'}</div></div>
            </div>
            <p className="text-xs text-muted-foreground">Pin mới hay nhỉnh hơn 100% thiết kế; PLAN dự kiến thay khoảng năm thứ 4–5.</p>
          </CardContent>
        </Card>

        <div className="grid grid-cols-2 gap-4 lg:col-span-2">
          <MiniStat icon={<BatteryFull className="size-3.5" />} label="Mức pin hiện tại" value={`${fmtNum(live.percent)}%`} hint={`${fmtNum(live.remainingMWh)} mWh`} />
          <MiniStat icon={<Plug className="size-3.5" />} label="Công suất sạc / xả" value={strFlowValue} hint={strFlowHint} />
          <MiniStat icon={<Gauge className="size-3.5" />} label="Dung lượng đầy / thiết kế" value={`${fmtNum((live.fullMWh ?? 0) / 1000, 1)} / ${fmtNum((live.designMWh ?? 0) / 1000, 1)} Wh`} />
          <MiniStat icon={<Repeat className="size-3.5" />} label="Chu kỳ sạc" value={fmtNum(live.cycleCount)} hint="Pin Li-ion thường bền 500–1000 chu kỳ" />
        </div>
      </div>

      <Card>
        <CardHeader>
          <CardTitle>Độ khoẻ theo thời gian</CardTitle>
          <CardDescription>% dung lượng đầy so với thiết kế · vạch vàng 80% (chú ý), vạch đỏ 60% (thay pin)</CardDescription>
        </CardHeader>
        <CardContent>
          {lstHistory.length < 2 ? (
            <p className="text-sm text-muted-foreground">Chưa đủ dữ liệu lịch sử.</p>
          ) : (
            <ChartContainer config={CHART_CONFIG} className="h-64 w-full">
              <LineChart data={lstHistory} margin={{ left: 4, right: 16, top: 8 }}>
                <CartesianGrid vertical={false} strokeDasharray="3 3" />
                <XAxis dataKey="date" tickFormatter={fmtDate} tickLine={false} axisLine={false} tickMargin={8} minTickGap={24} />
                <YAxis domain={[Math.floor(dblMin), Math.ceil(dblMax)]} tickLine={false} axisLine={false} width={40} tickFormatter={(v: number) => `${v}%`} />
                <ReferenceLine y={80} stroke="var(--color-warning)" strokeDasharray="4 4" />
                <ReferenceLine y={60} stroke="var(--color-critical)" strokeDasharray="4 4" />
                <ChartTooltip content={<ChartTooltipContent labelFormatter={(v) => fmtDate(String(v))} />} />
                <Line dataKey="healthPercent" type="monotone" stroke="var(--color-healthPercent)" strokeWidth={2} dot={{ r: 4 }} activeDot={{ r: 6 }} />
              </LineChart>
            </ChartContainer>
          )}
        </CardContent>
      </Card>

      <div className="grid gap-4 lg:grid-cols-5">
        <Card className="lg:col-span-3">
          <CardHeader>
            <CardTitle className="flex items-center gap-2"><CalendarClock className="size-4" /> Lịch sử theo ngày</CardTitle>
            <CardDescription>Giờ dùng cắm điện / chạy pin mỗi kỳ (Windows ghi)</CardDescription>
          </CardHeader>
          <CardContent>
            <div className="max-h-72 overflow-auto [scrollbar-gutter:stable]">
              <table className="w-full min-w-[560px] whitespace-nowrap text-sm [&_th]:px-2 [&_td]:px-2">
                <thead className="sticky top-0 bg-card text-xs text-muted-foreground">
                  <tr className="border-b text-left">
                    <th className="py-2 font-medium">Từ ngày</th>
                    <th className="py-2 text-right font-medium">Đầy (mWh)</th>
                    <th className="py-2 text-right font-medium">Khoẻ</th>
                    <th className="py-2 text-right font-medium">Chu kỳ</th>
                    <th className="py-2 text-right font-medium">Cắm điện</th>
                    <th className="py-2 text-right font-medium">Chạy pin</th>
                  </tr>
                </thead>
                <tbody className="tabular-nums">
                  {[...lstHistory].reverse().map((p) => (
                    <tr key={p.date + p.fullMWh} className="border-b last:border-0">
                      <td className="py-2">{fmtDate(p.date)}</td>
                      <td className="py-2 text-right">{fmtNum(p.fullMWh)}</td>
                      <td className="py-2 text-right">{fmtNum(p.healthPercent, 1)}%</td>
                      <td className="py-2 text-right">{p.cycleCount}</td>
                      <td className="py-2 text-right">{fmtNum(p.acHours, 1)} h</td>
                      <td className="py-2 text-right">{fmtNum(p.dcHours, 1)} h</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </CardContent>
        </Card>

        <CareChecklist />
      </div>
    </div>
  )
}
