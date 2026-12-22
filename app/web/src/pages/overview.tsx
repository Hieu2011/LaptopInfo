import { useMemo } from 'react'
import { BatteryCharging, Cpu, Fan, Gpu, HardDrive, MemoryStick, MonitorCog, Plug, RefreshCw, Zap } from 'lucide-react'
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card'
import { Skeleton } from '@/components/ui/skeleton'
import { ErrorBox, Meter, PageHeader, StatusBadge, fmtNum } from '@/components/status'
import { StatCard } from '@/components/stat-card'
import { useRpc } from '@/hooks/use-rpc'
import type { OverviewInfo } from '@/lib/types'
import { levelCharge, levelCpuTemp, levelDiskFree, levelGpuTemp, levelRam, type Level } from '@/lib/thresholds'

interface Alert {
  level: Level
  title: string
  detail: string
}

/** Cảnh báo theo thói quen trong PLAN.md */
function buildAlerts(o: OverviewInfo): Alert[] {
  const lst: Alert[] = []
  const boolGaming = o.gamesRunning.length > 0
  const lvCharge = levelCharge(o.battery.percent, o.gHelper.chargeLimit, o.battery.powerOnline)
  if (lvCharge !== 'good' && lvCharge !== 'unknown')
    lst.push({ level: lvCharge, title: `Pin ${fmtNum(o.battery.percent)}% vượt giới hạn sạc`, detail: 'Kéo giới hạn sạc sang mức khác rồi về 60% để áp lại. Lần sau mở máy rồi mới cắm sạc.' })
  if (o.gHelper.chargeLimit !== null && o.gHelper.chargeLimit !== 60 && o.battery.powerOnline)
    lst.push({ level: 'warning', title: `Giới hạn sạc đang ${o.gHelper.chargeLimit}%`, detail: 'Đang cắm điện dài ngày thì nên để 60%.' })
  if (o.gpu.dgpuActive && !boolGaming)
    lst.push({ level: 'warning', title: 'Card NVIDIA đang bật mà không có game', detail: 'Chuyển về Eco + Silent (nhớ thoát hẳn Riot Client trước).' })
  const lvCpu = levelCpuTemp(o.sensors.cpuTempC, boolGaming)
  if (lvCpu === 'critical')
    lst.push({ level: 'critical', title: `CPU ${o.sensors.cpuTempC}°C`, detail: boolGaming ? 'Đang chơi game: kê cao đuôi máy, giới hạn 60 FPS.' : 'Làm việc nhẹ mà trên 70°C: kiểm tra app nặng, về Silent.' })
  for (const d of o.disks) {
    const lv = levelDiskFree(d.freePercent)
    if (lv !== 'good') lst.push({ level: lv, title: `Ổ ${d.name} chỉ còn ${fmtNum(d.freePercent)}% trống`, detail: 'Giữ trống ít nhất 15–20% mỗi ổ.' })
  }
  return lst
}

export function OverviewPage() {
  const { data: o, error, loading, refresh } = useRpc<OverviewInfo>('overview.get', 5000)
  const lstAlerts = useMemo(() => (o ? buildAlerts(o) : []), [o])

  if (error && !o) return <ErrorBox message={error} />
  if (!o) return <OverviewSkeleton />

  const boolGaming = o.gamesRunning.length > 0
  const lvCpu = levelCpuTemp(o.sensors.cpuTempC, boolGaming)
  const lvCharge = levelCharge(o.battery.percent, o.gHelper.chargeLimit, o.battery.powerOnline)
  const lvRam = levelRam(o.memory.usedPercent)
  const boolGpuAwake = o.gpu.dgpuActive && o.sensors.gpuTempC !== null
  const lvGpu = boolGpuAwake ? levelGpuTemp(o.sensors.gpuTempC) : 'good'
  const { power: p, battery: bat } = o

  return (
    <div className="space-y-6">
      <PageHeader
        title="Tổng quan"
        description={`Cập nhật ${o.time} · mỗi 5 giây khi cửa sổ đang mở`}
        action={
          <button type="button" onClick={() => refresh()} className="inline-flex items-center gap-1.5 rounded-lg border px-3 py-1.5 text-sm text-muted-foreground hover:bg-accent hover:text-foreground">
            <RefreshCw className={loading ? 'size-3.5 animate-spin' : 'size-3.5'} /> Làm mới
          </button>
        }
      />

      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-3">
        <StatCard icon={<Cpu className="size-4" />} title="Nhiệt CPU" value={fmtNum(o.sensors.cpuTempC)} unit="°C" level={lvCpu}>
          <div className="flex items-center justify-between text-xs text-muted-foreground">
            <span className="flex items-center gap-1"><Fan className="size-3.5" /> {fmtNum(o.sensors.cpuFanRpm)} RPM</span>
            <span>Tải {fmtNum(o.cpuLoadPercent)}%</span>
          </div>
          <p className="text-xs text-muted-foreground">{boolGaming ? 'Ngưỡng khi chơi game: dưới 80°C' : 'Ngưỡng làm việc nhẹ: 45–55°C'}</p>
        </StatCard>

        <StatCard
          icon={<Gpu className="size-4" />}
          title="Nhiệt GPU (NVIDIA)"
          value={boolGpuAwake ? fmtNum(o.sensors.gpuTempC) : o.gpu.dgpuActive ? 'Nghỉ' : 'Tắt'}
          unit={boolGpuAwake ? '°C' : undefined}
          level={lvGpu}
          levelText={boolGpuAwake ? undefined : o.gpu.dgpuActive ? 'Đang ngủ' : 'Eco'}
        >
          <div className="flex items-center justify-between text-xs text-muted-foreground">
            <span className="flex items-center gap-1"><Fan className="size-3.5" /> {fmtNum(o.sensors.gpuFanRpm)} RPM</span>
            <span>iGPU Intel {fmtNum(p.igpuW, 1)} W</span>
          </div>
          <p className="text-xs text-muted-foreground">{boolGpuAwake ? 'Ngưỡng: dưới 75°C tốt, trên 85°C nóng' : o.gpu.dgpuActive ? 'Không app nào dùng card, app không đọc để khỏi đánh thức' : 'Card đang tắt (Eco) — không đọc để khỏi đánh thức card'}</p>
        </StatCard>

        <StatCard icon={<Zap className="size-4" />} title="Công suất CPU" value={fmtNum(p.cpuPackageW, 1)} unit="W" level={p.cpuPackageW === null ? 'unknown' : 'good'} levelText={p.cpuPackageW === null ? undefined : 'Đo trực tiếp'}>
          <div className="flex items-center justify-between text-xs text-muted-foreground">
            <span>Nhân CPU {fmtNum(p.cpuCoresW, 1)} W</span>
            <span>{bat.chargeW ? `Sạc vào pin ${fmtNum(bat.chargeW, 1)} W` : bat.dischargeW ? `Cả máy ${fmtNum(bat.dischargeW, 1)} W` : bat.powerOnline ? 'Pin đang giữ, không sạc' : '—'}</span>
          </div>
          <p className="text-xs text-muted-foreground">Bộ đếm Intel RAPL của Windows · W cả máy xem ở trang Nhiệt & điện</p>
        </StatCard>

        <StatCard
          icon={o.battery.powerOnline ? <Plug className="size-4" /> : <BatteryCharging className="size-4" />}
          title="Pin"
          value={fmtNum(o.battery.percent)}
          unit="%"
          level={lvCharge}
          levelText={lvCharge === 'good' ? 'Đúng giới hạn' : undefined}
        >
          <Meter value={o.battery.percent ?? 0} level={lvCharge} />
          <p className="text-xs text-muted-foreground">
            {o.battery.powerOnline ? 'Đang cắm điện' : 'Đang chạy pin'} · giới hạn {o.gHelper.chargeLimit ?? '—'}% · khoẻ {fmtNum(o.battery.healthPercent, 1)}%
          </p>
        </StatCard>

        <StatCard icon={<MemoryStick className="size-4" />} title="RAM" value={fmtNum(o.memory.usedGB, 1)} unit={`/ ${fmtNum(o.memory.totalGB, 1)} GB`} level={lvRam}>
          <Meter value={o.memory.usedPercent} level={lvRam} />
          <p className="text-xs text-muted-foreground">Đang dùng {fmtNum(o.memory.usedPercent)}%</p>
        </StatCard>

        <StatCard
          icon={<MonitorCog className="size-4" />}
          title="Chế độ máy"
          value={o.gpu.dgpuActive ? 'Standard' : 'Eco'}
          level={o.gpu.dgpuActive && !boolGaming ? 'warning' : 'good'}
          levelText={o.gpu.dgpuActive ? (boolGaming ? 'Đang chơi' : 'NVIDIA bật') : 'NVIDIA tắt'}
        >
          <p className="text-xs text-muted-foreground">Chế độ {o.gHelper.performanceMode ?? '—'} · GPU Mode {o.gHelper.gpuModeSetting ?? '—'}</p>
          {boolGaming && <p className="truncate text-xs text-muted-foreground">Game: {o.gamesRunning.join(', ')}</p>}
        </StatCard>
      </div>

      <div className="grid gap-4 lg:grid-cols-5">
        <Card className="lg:col-span-3">
          <CardHeader>
            <CardTitle>Cần để ý</CardTitle>
            <CardDescription>Đối chiếu thói quen và ngưỡng trong PLAN.md</CardDescription>
          </CardHeader>
          <CardContent>
            {lstAlerts.length === 0 ? (
              <div className="flex items-center gap-3 rounded-lg border border-dashed px-4 py-6">
                <StatusBadge level="good" text="Mọi thứ ổn" />
                <span className="text-sm text-muted-foreground">Không có gì lệch so với plan.</span>
              </div>
            ) : (
              <ul className="space-y-2">
                {lstAlerts.map((a) => (
                  <li key={a.title} className="flex gap-3 rounded-lg border px-3 py-2.5">
                    <div className="pt-0.5"><StatusBadge level={a.level} /></div>
                    <div>
                      <div className="text-sm font-medium">{a.title}</div>
                      <div className="text-xs text-muted-foreground">{a.detail}</div>
                    </div>
                  </li>
                ))}
              </ul>
            )}
          </CardContent>
        </Card>

        <Card className="lg:col-span-2">
          <CardHeader>
            <CardTitle className="flex items-center gap-2"><HardDrive className="size-4" /> Ổ đĩa</CardTitle>
            <CardDescription>Giữ trống trên 20%</CardDescription>
          </CardHeader>
          <CardContent className="space-y-4">
            {o.disks.map((d) => {
              const lv = levelDiskFree(d.freePercent)
              return (
                <div key={d.name} className="space-y-1.5">
                  <div className="flex items-center justify-between text-sm">
                    <span className="font-medium">{d.name} <span className="font-normal text-muted-foreground">{d.label}</span></span>
                    <span className="tabular-nums text-muted-foreground">trống {fmtNum(d.freeGB)} / {fmtNum(d.totalGB)} GB</span>
                  </div>
                  <Meter value={100 - d.freePercent} level={lv} />
                </div>
              )
            })}
          </CardContent>
        </Card>
      </div>
    </div>
  )
}

function OverviewSkeleton() {
  return (
    <div className="space-y-6">
      <Skeleton className="h-8 w-48" />
      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        {[0, 1, 2, 3].map((i) => <Skeleton key={i} className="h-36 rounded-xl" />)}
      </div>
      <Skeleton className="h-64 rounded-xl" />
    </div>
  )
}
