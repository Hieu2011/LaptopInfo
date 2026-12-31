import { useState } from 'react'
import { Bar, BarChart, CartesianGrid, XAxis, YAxis } from 'recharts'
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card'
import { ChartContainer, ChartLegend, ChartLegendContent, ChartTooltip, ChartTooltipContent, type ChartConfig } from '@/components/ui/chart'
import { Skeleton } from '@/components/ui/skeleton'
import { Notice, Row, Segmented, Select } from '@/components/controls'
import { ErrorBox, PageHeader, fmtNum } from '@/components/status'
import { useRpc } from '@/hooks/use-rpc'
import { call } from '@/lib/bridge'
import { fmtDay, fmtMoney } from '@/lib/format'
import type { ReportInfo } from '@/lib/types'

const COST_CONFIG = { homeCost: { label: 'Ở nhà (đ)', color: 'var(--chart-1)' }, workCost: { label: 'Công ty (đ)', color: 'var(--chart-2)' } } satisfies ChartConfig

function Tile({ label, value, hint }: { label: string; value: string; hint: string }) {
  return (
    <div className="rounded-xl border bg-card px-4 py-3">
      <div className="text-xs text-muted-foreground">{label}</div>
      <div className="mt-1 text-2xl font-semibold tabular-nums">{value}</div>
      <div className="text-xs text-muted-foreground">{hint}</div>
    </div>
  )
}

export function ReportsPage() {
  const [intDays, setDays] = useState(30)
  const [strError, setError] = useState<string | null>(null)
  const { data: r, error, setData } = useRpc<ReportInfo>('report.get', 0, { days: intDays })

  if (error && !r) return <ErrorBox message={error} />
  if (!r) return <Skeleton className="h-96 rounded-xl" />

  const setTariff = (tier: number, vat: number) =>
    call<ReportInfo>('report.tariff', { tier, vat, days: intDays })
      .then((objResult) => {
        setData(objResult)
        setError(null)
      })
      .catch((objErr: Error) => setError(objErr.message))

  return (
    <div className="space-y-6">
      <PageHeader
        title="Báo cáo tiền điện"
        description="Số W là ước tính, lệch khoảng 10–15%, chưa gồm màn hình rời. Số liệu giữ 90 ngày"
        action={<Segmented label="Khoảng thời gian" value={intDays} onChange={setDays} options={[7, 30, 90].map((v) => ({ value: v, label: `${v} ngày` }))} />}
      />
      {strError && <Notice level="critical">{strError}</Notice>}
      {!r.agentRunning && <Notice level="warning">Phần chạy nền chưa bật nên đang không ghi thêm số liệu.</Notice>}

      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <Tile label="Tiền điện ở nhà" value={fmtMoney(r.homeCost)} hint={`Công ty ${fmtMoney(r.workCost)} · tổng ${fmtMoney(r.cost)}`} />
        <Tile label="Điện đã dùng" value={`${fmtNum(r.kwh, 2)} kWh`} hint={`${fmtMoney(r.pricePerKwh)} mỗi kWh, đã gồm VAT ${r.vatNow}%`} />
        <Tile label="Trung bình mỗi ngày" value={fmtMoney(r.avgCostPerDay)} hint={`Cả nhà và công ty, ${r.days.length} ngày có mở máy`} />
        <Tile label="Thời gian dùng máy" value={`${fmtNum(r.hours, 1)} giờ`} hint={`Card rời chạy ${fmtNum(r.days.reduce((s, d) => s + d.dgpuHours, 0), 1)} giờ`} />
      </div>

      <Card>
        <CardHeader><CardTitle>Tiền điện theo ngày</CardTitle><CardDescription>Công ty là Thứ 2–6, 8h–16h30, trừ lễ 1/1, 30/4, 1/5, 2/9. Ngày nghỉ phép và Tết vẫn tính là công ty</CardDescription></CardHeader>
        <CardContent>
          {r.days.length === 0 ? (
            <p className="py-16 text-center text-sm text-muted-foreground">Chưa có số liệu. App bắt đầu ghi từ lúc phần chạy nền được bật.</p>
          ) : (
            <ChartContainer config={COST_CONFIG} className="h-60 w-full">
              <BarChart data={r.days} margin={{ left: 0, right: 12, top: 8 }}>
                <CartesianGrid vertical={false} />
                <XAxis dataKey="date" tickFormatter={(v: string) => fmtDay(v)} tickLine={false} axisLine={false} tickMargin={8} minTickGap={24} />
                <YAxis tickLine={false} axisLine={false} width={64} tickFormatter={(v: number) => fmtMoney(v)} />
                <ChartTooltip cursor={{ fill: 'var(--muted)', opacity: 0.4 }} content={<ChartTooltipContent labelFormatter={(_, p) => fmtDay(String(p[0]?.payload?.date ?? ''), true)} />} />
                <ChartLegend content={<ChartLegendContent />} />
                <Bar dataKey="homeCost" stackId="a" fill="var(--color-homeCost)" stroke="var(--card)" strokeWidth={1} maxBarSize={36} isAnimationActive={false} />
                <Bar dataKey="workCost" stackId="a" fill="var(--color-workCost)" stroke="var(--card)" strokeWidth={1} radius={[4, 4, 0, 0]} maxBarSize={36} isAnimationActive={false} />
              </BarChart>
            </ChartContainer>
          )}
        </CardContent>
      </Card>

      <div className="grid gap-4 xl:grid-cols-3">
        <Card className="xl:col-span-2">
          <CardHeader><CardTitle>Chi tiết từng ngày</CardTitle></CardHeader>
          <CardContent>
            <div className="max-h-80 overflow-auto [scrollbar-gutter:stable]">
              <table className="w-full min-w-[620px] whitespace-nowrap text-sm tabular-nums [&_td]:px-1.5 [&_td]:py-2 [&_th]:px-1.5 [&_th]:py-2">
                <thead className="sticky top-0 bg-card text-right text-xs text-muted-foreground">
                  <tr className="border-b">
                    <th className="text-left font-medium">Ngày</th><th className="font-medium">Dùng máy</th><th className="font-medium">Chạy pin</th><th className="font-medium">kWh</th>
                    <th className="font-medium">Ở nhà</th><th className="font-medium">Công ty</th><th className="font-medium">W trung bình</th><th className="font-medium">CPU cao nhất</th><th className="font-medium">GPU cao nhất</th>
                  </tr>
                </thead>
                <tbody className="text-right">
                  {[...r.days].reverse().map((d) => (
                    <tr key={d.date} className="border-b last:border-0">
                      <td className="text-left">{fmtDay(d.date)}</td>
                      <td>{fmtNum(d.hours, 1)} h</td>
                      <td>{fmtNum(d.batteryHours, 1)} h</td>
                      <td>{fmtNum(d.kwh, 2)}</td>
                      <td>{fmtMoney(d.homeCost)}</td>
                      <td>{fmtMoney(d.workCost)}</td>
                      <td>{fmtNum(d.avgW)} W</td>
                      <td>{d.maxCpuC === null ? '—' : `${d.maxCpuC}°C`}</td>
                      <td>{d.maxGpuC === null ? '—' : `${d.maxGpuC}°C`}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle>Giá điện EVN</CardTitle>
            <CardDescription>Giá sinh hoạt áp dụng từ {r.tariffFrom}, chưa VAT. Chọn bậc cao nhất nhà mình hay chạm tới trong tháng</CardDescription>
          </CardHeader>
          <CardContent>
            <Select label="Bậc giá điện" value={r.tier} onChange={(v) => setTariff(v, r.vat)} options={r.tariffs.map((t) => ({ value: t.tier, label: `Bậc ${t.tier}: ${t.range}, ${fmtNum(t.price)} đ` }))} />
            <Row title="Thuế VAT" hint={r.vat === 0 ? `Tự động: tới 31/12/2026 là 8%, sau đó 10%` : `Đang tính mọi ngày theo ${r.vat}%`}><Segmented label="VAT" value={r.vat} onChange={(v) => setTariff(r.tier, v)} options={[0, 8, 10].map((v) => ({ value: v, label: v === 0 ? 'Tự động' : `${v}%` }))} /></Row>
          </CardContent>
        </Card>
      </div>
    </div>
  )
}
