import { HardDrive, MonitorX, Power, PowerOff, RefreshCw, Rocket, Zap } from 'lucide-react'
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card'
import { Skeleton } from '@/components/ui/skeleton'
import { StatCard } from '@/components/stat-card'
import { ErrorBox, Meter, PageHeader, StatusBadge, fmtNum } from '@/components/status'
import { useRpc } from '@/hooks/use-rpc'
import type { BootInfo, GpuErrorInfo, HealthInfo, SsdInfo, StartupItem } from '@/lib/types'
import { levelSsd, type Level } from '@/lib/thresholds'

const MAX_BOOTS = 15
const KIND_TEXT: Record<BootInfo['kind'], string> = { full: 'Từ đầu', fast: 'Fast Startup', resume: 'Thức từ ngủ đông' }

/** yyyy-MM-dd HH:mm → dd/MM HH:mm */
const fmtTime = (s: string) => `${s.slice(8, 10)}/${s.slice(5, 7)} ${s.slice(11)}`
const fmtSec = (n: number | null) => (n === null ? '—' : `${fmtNum(n, 1)} s`)
const isWithinDays = (s: string, intDays: number) => Date.now() - new Date(s.replace(' ', 'T')).getTime() <= intDays * 86_400_000

function bootStatus(b: BootInfo): { level: Level; text: string } {
  if (b.unclean && !b.fastFailed) return { level: 'critical', text: 'Tắt đột ngột' }
  if (b.fastFailed) return { level: 'warning', text: 'Fast Startup lỗi' }
  return { level: 'good', text: 'Bình thường' }
}

export function HealthPage() {
  const { data: h, error, loading, refresh } = useRpc<HealthInfo>('health.get')

  if (error && !h) return <ErrorBox message={error} />
  if (!h) return <Skeleton className="h-96 rounded-xl" />

  const objLast = h.boots.find((b) => b.kind === 'full')
  const intHard = h.boots.filter((b) => b.unclean && !b.fastFailed).length
  const intFastFail = h.boots.filter((b) => b.fastFailed).length
  const intGpuWeek = h.gpuErrors.filter((e) => isWithinDays(e.time, 7)).length

  return (
    <div className="space-y-6">
      <PageHeader
        title="Sức khoẻ máy"
        description={`${h.days} ngày gần nhất · đọc lúc ${h.generatedAt}`}
        action={
          <button type="button" onClick={() => refresh()} className="inline-flex items-center gap-1.5 rounded-lg border px-3 py-1.5 text-sm text-muted-foreground hover:bg-accent hover:text-foreground">
            <RefreshCw className={loading ? 'size-3.5 animate-spin' : 'size-3.5'} /> Đọc lại
          </button>
        }
      />

      <div className="grid gap-4 sm:grid-cols-2">
        <StatCard
          icon={<Power className="size-4" />}
          title="Mở máy từ đầu, lần gần nhất"
          value={objLast && objLast.firmwareSec !== null && objLast.windowsSec !== null ? fmtNum(objLast.firmwareSec + objLast.windowsSec) : '—'}
          unit="giây"
          level={objLast?.firmwareSec == null ? 'unknown' : objLast.firmwareSec <= 15 ? 'good' : 'warning'}
          levelText={objLast?.firmwareSec == null ? undefined : objLast.firmwareSec <= 15 ? 'BIOS bình thường' : 'BIOS chậm hơn mốc'}
        >
          <p className="text-xs text-muted-foreground">BIOS {fmtSec(objLast?.firmwareSec ?? null)} · Windows nạp {fmtSec(objLast?.windowsSec ?? null)} · chưa tính lúc gõ mật khẩu</p>
        </StatCard>

        <StatCard icon={<PowerOff className="size-4" />} title="Tắt đột ngột" value={fmtNum(intHard)} unit="lần" level={intHard === 0 ? 'good' : 'warning'}>
          <p className="text-xs text-muted-foreground">Mất điện, treo hoặc giữ nút nguồn. Không tính lỗi báo nhầm của Fast Startup.</p>
        </StatCard>

        <StatCard icon={<MonitorX className="size-4" />} title="Lỗi card đồ hoạ" value={fmtNum(intGpuWeek)} unit="lần / 7 ngày" level={intGpuWeek === 0 ? 'good' : intGpuWeek <= 10 ? 'warning' : 'critical'}>
          <p className="text-xs text-muted-foreground">{h.gpuErrors.length > 0 && `Lần cuối ${fmtTime(h.gpuErrors[0].time)} · `}{h.days} ngày: {h.gpuErrors.length} lần · đã bỏ dòng Windows ghi lặp</p>
        </StatCard>

        <StatCard
          icon={<Zap className="size-4" />}
          title="Fast Startup"
          value={h.fastStartupOn === null ? '—' : h.fastStartupOn ? 'Đang bật' : 'Đã tắt'}
          level={h.fastStartupOn === null ? 'unknown' : h.fastStartupOn ? 'warning' : 'good'}
          levelText={h.fastStartupOn ? 'Nên tắt' : undefined}
        >
          <p className="text-xs text-muted-foreground">Lỗi {intFastFail} lần trong {h.days} ngày{h.fastStartupOn === false ? ' · các lần này sẽ dừng tăng từ khi tắt' : ''}</p>
        </StatCard>
      </div>

      <SsdCard ssds={h.ssds} />

      <div className="grid gap-4 lg:grid-cols-5">
        <BootCard boots={h.boots} />
        <GpuErrorCard errors={h.gpuErrors} />
      </div>

      <StartupCard items={h.startups} />
    </div>
  )
}

function SsdCard({ ssds }: { ssds: SsdInfo[] }) {
  return (
    <Card>
      <CardHeader>
        <CardTitle className="flex items-center gap-2"><HardDrive className="size-4" /> Độ mòn SSD</CardTitle>
        <CardDescription>% tuổi thọ ghi đã dùng, do ổ tự báo · tới 90% thì tính chuyện thay ổ</CardDescription>
      </CardHeader>
      <CardContent className="grid gap-6 md:grid-cols-2">
        {ssds.map((d) => {
          const lv = levelSsd(d.usedPercent, d.criticalWarning || (d.mediaErrors ?? 0) > 0)
          return (
            <div key={d.index} className="space-y-2">
              <div className="flex items-start justify-between gap-2">
                <div className="min-w-0">
                  <div className="text-sm font-medium">{d.letters || `Ổ ${d.index}`}</div>
                  <div className="truncate text-xs text-muted-foreground">{d.model}</div>
                </div>
                <StatusBadge level={lv} />
              </div>
              <div className="flex items-baseline gap-1">
                <span className="text-2xl font-semibold tabular-nums">{fmtNum(d.usedPercent)}%</span>
                <span className="text-xs text-muted-foreground">đã mòn</span>
              </div>
              <Meter value={d.usedPercent ?? 0} level={lv} />
              <dl className="grid grid-cols-2 gap-x-4 gap-y-1 text-xs [&_dd]:text-right [&_dd]:tabular-nums [&_dt]:text-muted-foreground">
                <dt>Đã ghi</dt><dd>{fmtNum(d.writtenTB, 1)} TB</dd>
                <dt>Giờ hoạt động</dt><dd>{fmtNum(d.powerOnHours)} giờ</dd>
                <dt>Nhiệt độ</dt><dd>{fmtNum(d.tempC)}°C</dd>
                <dt>Lỗi đọc/ghi</dt><dd>{fmtNum(d.mediaErrors)}</dd>
                <dt>Mất nguồn đột ngột (từ lúc mới)</dt><dd>{fmtNum(d.unsafeShutdowns)} lần</dd>
              </dl>
            </div>
          )
        })}
      </CardContent>
    </Card>
  )
}

function BootCard({ boots }: { boots: BootInfo[] }) {
  return (
    <Card className="lg:col-span-3">
      <CardHeader>
        <CardTitle className="flex items-center gap-2"><Power className="size-4" /> Các lần mở máy</CardTitle>
        <CardDescription>{Math.min(MAX_BOOTS, boots.length)} lần gần nhất</CardDescription>
      </CardHeader>
      <CardContent>
        <div className="max-h-80 overflow-auto [scrollbar-gutter:stable]">
          <table className="w-full whitespace-nowrap text-sm [&_td]:px-2 [&_td]:py-2 [&_th]:px-2 [&_th]:py-2">
            <thead className="sticky top-0 bg-card text-xs text-muted-foreground">
              <tr className="border-b text-left [&_th]:font-medium">
                <th>Lúc</th><th>Kiểu</th><th className="text-right">BIOS</th><th className="text-right">Windows</th><th>Trạng thái</th>
              </tr>
            </thead>
            <tbody className="tabular-nums">
              {boots.slice(0, MAX_BOOTS).map((b, i) => {
                const objStatus = bootStatus(b)
                return (
                  <tr key={`${b.time}-${i}`} className="border-b last:border-0">
                    <td>{fmtTime(b.time)}</td>
                    <td className="text-muted-foreground">{KIND_TEXT[b.kind]}</td>
                    <td className="text-right">{fmtSec(b.firmwareSec)}</td>
                    <td className="text-right">{fmtSec(b.windowsSec)}</td>
                    <td><StatusBadge level={objStatus.level} text={objStatus.text} /></td>
                  </tr>
                )
              })}
            </tbody>
          </table>
        </div>
      </CardContent>
    </Card>
  )
}

function GpuErrorCard({ errors }: { errors: GpuErrorInfo[] }) {
  return (
    <Card className="lg:col-span-2">
      <CardHeader>
        <CardTitle className="flex items-center gap-2"><MonitorX className="size-4" /> Lỗi card đồ hoạ</CardTitle>
        <CardDescription>Mỗi dòng là một lần lỗi thật</CardDescription>
      </CardHeader>
      <CardContent>
        {errors.length === 0 ? (
          <StatusBadge level="good" text="Không có lỗi" />
        ) : (
          <ul className="max-h-80 overflow-auto text-sm tabular-nums">
            {errors.map((e, i) => (
              <li key={`${e.time}-${i}`} className="flex justify-between border-b py-2 pr-2 last:border-0">
                <span>{fmtTime(e.time)}</span>
                <span className="text-muted-foreground">mã {e.code}</span>
              </li>
            ))}
          </ul>
        )}
      </CardContent>
    </Card>
  )
}

function StartupCard({ items }: { items: StartupItem[] }) {
  const lstOn = items.filter((i) => i.enabled)
  const lstOff = items.filter((i) => !i.enabled)
  const intExtra = lstOn.filter((i) => !i.expected).length
  return (
    <Card>
      <CardHeader>
        <CardTitle className="flex items-center gap-2"><Rocket className="size-4" /> App tự chạy khi mở máy</CardTitle>
        <CardDescription>{intExtra === 0 ? 'Đúng như PLAN' : `${intExtra} app đang bật mà không có trong PLAN`}</CardDescription>
      </CardHeader>
      <CardContent className="space-y-4">
        <ul className="grid gap-x-6 md:grid-cols-2">
          {lstOn.map((i) => (
            <li key={`${i.source}-${i.name}`} className="flex items-center justify-between gap-3 border-b py-2">
              <span className="min-w-0">
                <span className="block truncate text-sm font-medium">{i.name}</span>
                <span className="block text-xs text-muted-foreground">{i.source}</span>
              </span>
              <StatusBadge level={i.expected ? 'good' : 'warning'} text={i.expected ? 'Trong PLAN' : 'Ngoài PLAN'} />
            </li>
          ))}
        </ul>
        {lstOff.length > 0 && (
          <p className="break-words text-xs text-muted-foreground">Đã tắt ({lstOff.length}): {lstOff.map((i) => i.name.replace(/_[0-9A-F]{32}$/i, '')).join(', ')}</p>
        )}
      </CardContent>
    </Card>
  )
}
