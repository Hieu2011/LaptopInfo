import { useState } from 'react'
import { CalendarCheck, Cpu } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card'
import { Skeleton } from '@/components/ui/skeleton'
import { Notice } from '@/components/controls'
import { ErrorBox, PageHeader, StatusBadge } from '@/components/status'
import { useRpc } from '@/hooks/use-rpc'
import { call } from '@/lib/bridge'
import { fmtDay } from '@/lib/format'
import type { MaintInfo, MaintItem } from '@/lib/types'
import type { Level } from '@/lib/thresholds'

const SOON_DAYS = 7
const todayText = () => {
  const dt = new Date()
  return `${dt.getFullYear()}-${String(dt.getMonth() + 1).padStart(2, '0')}-${String(dt.getDate()).padStart(2, '0')}`
}

function dueState(i: MaintItem): { level: Level; text: string } {
  if (i.daysLeft < 0) return { level: 'critical', text: `Trễ ${-i.daysLeft} ngày` }
  if (i.daysLeft === 0) return { level: 'warning', text: 'Tới hạn hôm nay' }
  if (i.days > SOON_DAYS && i.daysLeft <= SOON_DAYS) return { level: 'warning', text: `Còn ${i.daysLeft} ngày` }
  return { level: 'good', text: `Còn ${i.daysLeft} ngày` }
}

export function MaintenancePage() {
  const { data: m, error, setData } = useRpc<MaintInfo>('maint.get', 60_000)
  const [strBusy, setBusy] = useState<string | null>(null)
  const [strError, setError] = useState<string | null>(null)

  if (error && !m) return <ErrorBox message={error} />
  if (!m) return <Skeleton className="h-96 rounded-xl" />

  const mark = (id: string, done: boolean) => {
    setBusy(id)
    call<MaintInfo>('maint.set', { id, done })
      .then((objResult) => {
        setData(objResult)
        setError(null)
      })
      .catch((objErr: Error) => setError(objErr.message))
      .finally(() => setBusy(null))
  }
  const intDue = m.items.filter((i) => i.daysLeft <= 0).length

  return (
    <div className="space-y-6">
      <PageHeader title="Bảo dưỡng" description={intDue > 0 ? `${intDue} việc tới hạn` : 'Chưa có việc nào tới hạn'} />
      {strError && <Notice level="critical">{strError}</Notice>}

      <Card>
        <CardHeader>
          <CardTitle className="flex items-center gap-2"><CalendarCheck className="size-4" /> Lịch theo PLAN</CardTitle>
          <CardDescription>Làm xong bấm "Đã làm", app tính lại hạn từ hôm đó. Tới hạn thì icon khay nhắc mỗi ngày 1 lần</CardDescription>
        </CardHeader>
        <CardContent>
          <ul className="divide-y">
            {m.items.map((i) => {
              const objDue = dueState(i)
              const boolToday = i.lastDate === todayText()
              return (
                <li key={i.id} className="flex flex-wrap items-center gap-x-4 gap-y-2 py-3">
                  <div className="min-w-60 flex-1">
                    <div className="text-sm font-medium">{i.title}</div>
                    <div className="text-xs text-muted-foreground">{i.hint}</div>
                  </div>
                  <div className="text-right text-xs text-muted-foreground tabular-nums">
                    <div>Hạn {fmtDay(i.dueDate, true)}</div>
                    <div>{i.lastDate ? `Lần cuối ${fmtDay(i.lastDate, true)}` : 'Chưa ghi lần nào'}</div>
                  </div>
                  <div className="w-36 text-right"><StatusBadge level={objDue.level} text={objDue.text} /></div>
                  <div className="w-24 text-right">
                    {i.auto ? (
                      <span className="text-xs text-muted-foreground">Tự động</span>
                    ) : (
                      <Button size="sm" variant="outline" disabled={strBusy !== null} onClick={() => mark(i.id, !boolToday)}>{boolToday ? 'Bỏ đánh dấu' : 'Đã làm'}</Button>
                    )}
                  </div>
                </li>
              )
            })}
          </ul>
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle className="flex items-center gap-2"><Cpu className="size-4" /> BIOS và driver đồ hoạ</CardTitle>
          <CardDescription>Đối chiếu với trang hỗ trợ ASUS FX608JMI khi tới hạn kiểm tra</CardDescription>
        </CardHeader>
        <CardContent>
          <table className="w-full text-sm [&_td]:py-2 [&_th]:pb-1">
            <thead className="text-left text-xs text-muted-foreground">
              <tr><th className="font-medium">Thành phần</th><th className="font-medium">Phiên bản</th><th className="font-medium">Ngày phát hành</th></tr>
            </thead>
            <tbody className="tabular-nums">
              {[{ name: 'BIOS', version: m.biosVersion ?? '—', date: m.biosDate }, ...m.drivers].map((d) => (
                <tr key={d.name} className="border-t"><td>{d.name}</td><td>{d.version}</td><td>{fmtUsDate(d.date)}</td></tr>
              ))}
            </tbody>
          </table>
        </CardContent>
      </Card>
    </div>
  )
}

// Registry ghi kiểu Mỹ MM/dd/yyyy hoặc M-d-yyyy
function fmtUsDate(s: string | null): string {
  const arr = s?.split(/[/-]/)
  return arr?.length === 3 ? `${arr[1].padStart(2, '0')}/${arr[0].padStart(2, '0')}/${arr[2]}` : '—'
}
