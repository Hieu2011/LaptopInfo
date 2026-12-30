import { useState } from 'react'
import { AlertDialog } from '@base-ui/react/alert-dialog'
import { AppWindow, Clock, Loader2, Lock } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card'
import { Notice } from '@/components/controls'
import { fmtNum } from '@/components/status'
import { useRpc } from '@/hooks/use-rpc'
import { call } from '@/lib/bridge'
import type { AppCloseResult, AppItem, AppPeak, AppsAt, AppsInfo } from '@/lib/types'

const LIVE_MS = 3000
const fmtMB = (n: number) => (n >= 1024 ? `${fmtNum(n / 1024, 1)} GB` : `${fmtNum(n)} MB`)
const fmtCpu = (n: number | null) => `${fmtNum(n, 1)}%`

type Step = 'ask' | 'busy' | 'stuck'

/** 5 app ăn CPU + 5 app ăn RAM nhất, kèm nút tắt */
export function AppsCard() {
  const { data: a, error, refresh } = useRpc<AppsInfo>('apps.get', LIVE_MS)
  const [objApp, setApp] = useState<AppItem | null>(null)
  const [boolOpen, setOpen] = useState(false)
  const [step, setStep] = useState<Step>('ask')
  const [strNote, setNote] = useState('')
  const [objDone, setDone] = useState<{ level: 'good' | 'warning'; text: string } | null>(null)

  const ask = (i: AppItem) => {
    setApp(i)
    setStep('ask')
    setNote('')
    setDone(null)
    setOpen(true)
  }
  const run = (strMethod: 'apps.close' | 'apps.kill' | 'apps.restartShell') => {
    if (!objApp) return
    setStep('busy')
    call<AppCloseResult>(strMethod, { name: objApp.name })
      .then((r) => {
        if (r.left === 0) {
          setDone({ level: 'good', text: strMethod === 'apps.restartShell' ? 'Đã khởi động lại taskbar.' : `Đã tắt ${objApp.title}.` })
          setOpen(false)
        } else if (r.denied || strMethod !== 'apps.close') {
          setDone({ level: 'warning', text: `${objApp.title} còn ${r.left} tiến trình chưa tắt được, có thể đang chạy quyền admin. Mở Task Manager để tắt.` })
          setOpen(false)
        } else {
          setNote(r.hadWindow ? `Còn ${r.left} tiến trình chưa tắt. Có thể app đang hỏi lưu file, hoặc còn chạy ẩn ở khay.` : 'App này chạy ẩn, không có cửa sổ để đóng nhẹ nhàng.')
          setStep('stuck')
        }
      })
      .catch((objErr: Error) => {
        setDone({ level: 'warning', text: objErr.message })
        setOpen(false)
      })
      .finally(() => refresh())
  }

  const boolShell = objApp?.action === 'restart'
  return (
    <Card>
      <CardHeader>
        <CardTitle className="flex items-center gap-2"><AppWindow className="size-4" /> App đang ăn máy</CardTitle>
        <CardDescription>{a ? `CPU ${fmtCpu(a.cpu)} · RAM ${fmtNum(a.usedGB, 1)}/${fmtNum(a.totalGB, 1)} GB · cập nhật mỗi 3 giây` : 'Đang đo…'}</CardDescription>
      </CardHeader>
      <CardContent className="space-y-4">
        {objDone && <Notice level={objDone.level}>{objDone.text}</Notice>}
        {error && !a && <Notice level="warning">{error}</Notice>}
        {a && (
          <div className="grid gap-x-10 gap-y-6 lg:grid-cols-2">
            <AppList title="Ăn CPU nhất" items={a.topCpu} value={(i) => fmtCpu(i.cpu)} onAsk={ask} />
            <AppList title="Ăn RAM nhất" items={a.topMem} value={(i) => fmtMB(i.memMB)} onAsk={ask} />
          </div>
        )}
      </CardContent>

      <AlertDialog.Root open={boolOpen} onOpenChange={(v) => step !== 'busy' && setOpen(v)}>
        <AlertDialog.Portal>
          <AlertDialog.Backdrop className="fixed inset-0 z-50 bg-black/60" />
          <AlertDialog.Popup className="fixed top-1/2 left-1/2 z-50 w-[min(28rem,calc(100vw-2rem))] -translate-x-1/2 -translate-y-1/2 rounded-xl border bg-card p-6 text-card-foreground shadow-xl outline-none">
            <AlertDialog.Title className="text-base font-semibold">{boolShell ? 'Khởi động lại taskbar?' : step === 'stuck' ? `Buộc tắt ${objApp?.title}?` : `Tắt ${objApp?.title}?`}</AlertDialog.Title>
            <AlertDialog.Description render={<div />} className="mt-2 space-y-2 text-sm text-muted-foreground">
              {boolShell ? (
                <p>Taskbar biến mất vài giây rồi hiện lại. Các cửa sổ thư mục đang mở sẽ đóng, file đang chép dở sẽ dừng.</p>
              ) : step === 'stuck' ? (
                <>
                  <p>{strNote}</p>
                  <p>Buộc tắt thì <strong className="text-foreground">phần chưa lưu sẽ mất</strong>.</p>
                </>
              ) : (
                <>
                  <p>{objApp?.count} tiến trình, đang dùng {fmtMB(objApp?.memMB ?? 0)} RAM. Tắt hết mọi cửa sổ của app này.</p>
                  <p>App được đóng như bấm dấu X. Nhớ lưu việc đang làm trước.</p>
                </>
              )}
            </AlertDialog.Description>
            <div className="mt-6 flex justify-end gap-2">
              <AlertDialog.Close render={<Button variant="outline" disabled={step === 'busy'} />}>{step === 'stuck' ? 'Để yên' : 'Thôi'}</AlertDialog.Close>
              <Button variant="destructive" disabled={step === 'busy'} onClick={() => run(boolShell ? 'apps.restartShell' : step === 'stuck' ? 'apps.kill' : 'apps.close')}>
                {step === 'busy' && <Loader2 className="animate-spin" />}
                {step === 'busy' ? 'Đang chờ app đóng' : boolShell ? 'Khởi động lại' : step === 'stuck' ? 'Buộc tắt' : 'Tắt'}
              </Button>
            </div>
          </AlertDialog.Popup>
        </AlertDialog.Portal>
      </AlertDialog.Root>
    </Card>
  )
}

function AppList({ title, items, value, onAsk }: { title: string; items: AppItem[]; value: (i: AppItem) => string; onAsk: (i: AppItem) => void }) {
  return (
    <section className="min-w-0">
      <h3 className="mb-1 text-xs font-medium text-muted-foreground">{title}</h3>
      {items.length === 0 && <p className="py-3 text-sm text-muted-foreground">Máy đang rảnh</p>}
      <ul className="divide-y">
        {items.map((i) => (
          <li key={i.name} className="flex h-12 items-center gap-3">
            <div className="min-w-0 flex-1">
              <div className="truncate text-sm font-medium" title={`${i.title} (${i.name})`}>{i.title}</div>
              <div className="truncate text-xs text-muted-foreground" title={i.reason ?? undefined}>{i.reason ?? `${i.count} tiến trình`}</div>
            </div>
            <span className="text-sm font-medium tabular-nums">{value(i)}</span>
            <div className="flex w-28 justify-end">
              {i.action ? (
                <Button variant="outline" size="sm" aria-label={`${i.action === 'restart' ? 'Khởi động lại' : 'Tắt'} ${i.title}`} onClick={() => onAsk(i)}>{i.action === 'restart' ? 'Khởi động lại' : 'Tắt'}</Button>
              ) : (
                <Lock className="mr-3 size-3.5 text-muted-foreground" aria-label="Không tắt được" />
              )}
            </div>
          </li>
        ))}
      </ul>
    </section>
  )
}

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
