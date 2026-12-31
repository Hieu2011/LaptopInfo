import { Clock } from 'lucide-react'
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card'
import { Notice } from '@/components/controls'
import { fmtNum } from '@/components/status'
import { useRpc } from '@/hooks/use-rpc'
import { fmtCpu, fmtMB } from '@/lib/format'
import type { AppPeak, AppsAt } from '@/lib/types'

/** App ăn máy tại 1 mốc trong biểu đồ hôm nay */
export function AppsAtCard({ times, picked, onPick }: { times: string[]; picked: string | null; onPick: (s: string) => void }) {
  const strTime = picked ?? times.at(-1) ?? '00:00'
  const { data: r, error } = useRpc<AppsAt>('apps.at', 60_000, { minute: Number(strTime.slice(0, 2)) * 60 + Number(strTime.slice(3, 5)) })
  return (
    <Card>
      <CardHeader>
        <CardTitle className="flex items-center gap-2"><Clock className="size-4" /> Lúc đó app nào ăn máy</CardTitle>
        <CardDescription>Bấm vào biểu đồ hôm nay hoặc chọn giờ. Số ghi là mức cao nhất trong 5 phút đó</CardDescription>
      </CardHeader>
      <CardContent className="space-y-4">
        <div className="flex flex-wrap items-center gap-3">
          <select aria-label="Chọn giờ" value={strTime} onChange={(e) => onPick(e.target.value)} className="h-8 rounded-lg border border-input bg-card px-2 text-sm">
            {times.map((s) => <option key={s} value={s} className="bg-card">{s}</option>)}
          </select>
          {r?.memPct != null && <span className="text-sm text-muted-foreground">RAM dùng {fmtNum(r.memPct)}%</span>}
        </div>
        {error && <Notice level="warning">{error}</Notice>}
        {r && r.memPct === null && <p className="text-sm text-muted-foreground">Chưa ghi app ở mốc này.</p>}
        {r && r.memPct !== null && (
          <div className="grid gap-x-10 gap-y-6 lg:grid-cols-2">
            <PeakList title="Ăn CPU nhất" items={r.cpu} fmt={fmtCpu} />
            <PeakList title="Ăn RAM nhất" items={r.mem} fmt={fmtMB} />
          </div>
        )}
      </CardContent>
    </Card>
  )
}

function PeakList({ title, items, fmt }: { title: string; items: AppPeak[]; fmt: (n: number) => string }) {
  return (
    <section className="min-w-0">
      <h3 className="mb-1 text-xs font-medium text-muted-foreground">{title}</h3>
      {items.length === 0 && <p className="py-2 text-sm text-muted-foreground">Máy đang rảnh</p>}
      <ul className="divide-y">
        {items.map((i) => (
          <li key={i.name} className="flex items-center justify-between gap-3 py-2 text-sm">
            <span className="truncate" title={i.name}>{i.title}</span>
            <span className="font-medium tabular-nums">{fmt(i.value)}</span>
          </li>
        ))}
      </ul>
    </section>
  )
}
