import { Fragment, useEffect, useState, type ReactNode } from 'react'
import { AlertDialog } from '@base-ui/react/alert-dialog'
import { AppWindow, ArrowDown, ArrowUp, ChevronRight, Loader2, Lock, Search } from 'lucide-react'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Card, CardContent } from '@/components/ui/card'
import { Skeleton } from '@/components/ui/skeleton'
import { Notice, Segmented } from '@/components/controls'
import { ErrorBox, PageHeader, fmtNum } from '@/components/status'
import { useRpc } from '@/hooks/use-rpc'
import { call } from '@/lib/bridge'
import { fmtCpu, fmtMB } from '@/lib/format'
import { cn } from '@/lib/utils'
import type { AppCloseResult, AppItem, AppsInfo } from '@/lib/types'

const LIVE_MS = 3000
const fmtIo = (n: number | null) => (n === null || n < 0.05 ? '0' : `${fmtNum(n, n < 100 ? 1 : 0)} MB/s`)

type SortKey = 'title' | 'cpu' | 'memMB' | 'ioMB'
type Step = 'ask' | 'busy' | 'stuck'
const COLS: { key: SortKey; label: string }[] = [
  { key: 'title', label: 'Tên' },
  { key: 'cpu', label: 'CPU' },
  { key: 'memMB', label: 'RAM' },
  { key: 'ioMB', label: 'Đọc/ghi' },
]

const dicIcon = new Map<string, string>() // giữ lại khi qua trang khác

// Bỏ dấu để gõ "trinh duyet" vẫn ra
const plain = (s: string) => s.normalize('NFD').replace(/\p{M}/gu, '').replace(/đ/gi, 'd').toLowerCase()

function compare(a: AppItem, b: AppItem, key: SortKey) {
  if (key === 'title') return a.title.localeCompare(b.title, 'vi')
  return (b[key] ?? 0) - (a[key] ?? 0) || b.memMB - a.memMB
}

export function AppsPage() {
  const [strOpen, setOpenApp] = useState('')
  const { data: a, error, refresh } = useRpc<AppsInfo>('apps.get', LIVE_MS, { open: strOpen })
  const [strFind, setFind] = useState('')
  const [intKind, setKind] = useState(0)
  const [sort, setSort] = useState<{ key: SortKey; flip: boolean }>({ key: 'cpu', flip: false })
  const [lstFrozen, setFrozen] = useState<string[] | null>(null) // đang rê chuột → giữ nguyên thứ tự
  const [, setIconAt] = useState(0)

  const [objApp, setApp] = useState<AppItem | null>(null)
  const [boolAsk, setAsk] = useState(false)
  const [step, setStep] = useState<Step>('ask')
  const [strNote, setNote] = useState('')
  const [objDone, setDone] = useState<{ level: 'good' | 'warning'; text: string } | null>(null)

  // Icon chỉ hỏi 1 lần cho mỗi app
  useEffect(() => {
    const lstNeed = (a?.apps ?? []).filter((i) => !dicIcon.has(i.name)).map((i) => i.name)
    if (lstNeed.length === 0) return
    lstNeed.forEach((s) => dicIcon.set(s, ''))
    call<Record<string, string>>('apps.icons', { names: lstNeed })
      .then((r) => {
        Object.entries(r).forEach(([k, v]) => dicIcon.set(k, v))
        setIconAt(Date.now())
      })
      .catch(() => {}) // thiếu icon vẫn dùng bình thường
  }, [a])

  if (error && !a) return <ErrorBox message={error} />
  if (!a) return <Skeleton className="h-96 rounded-xl" />

  const strWant = plain(strFind.trim())
  const lst = a.apps
    .filter((i) => (intKind === 0 || i.mine === (intKind === 1)) && (!strWant || plain(`${i.title} ${i.name}`).includes(strWant)))
    .sort((x, y) => compare(x, y, sort.key) * (sort.flip ? -1 : 1))
  if (lstFrozen) {
    const dicPos = new Map(lstFrozen.map((s, n) => [s, n])) // app mới mở nằm cuối, xếp theo tên
    const pos = (i: AppItem) => dicPos.get(i.name) ?? lstFrozen.length
    lst.sort((x, y) => pos(x) - pos(y) || x.name.localeCompare(y.name))
  }
  const lstGpu = a.apps.filter((i) => i.gpu).map((i) => i.title)
  const strGpu = a.gpuState === 'off' ? 'Card rời đang ngắt (Eco)' : a.gpuState === 'sleep' ? 'Card rời đang ngủ, không app nào dùng' : lstGpu.length > 0 ? `Card rời đang được dùng bởi: ${lstGpu.join(', ')}` : 'Card rời đang bật, không app nào của anh dùng'

  // Tổng cả máy, không đổi theo ô tìm / bộ lọc
  const dicTotal: Record<SortKey, string> = {
    title: 'Cả máy',
    cpu: a.cpuGHz === null ? fmtCpu(a.cpu) : `${fmtNum(a.cpuGHz, 1)}${a.cpuMaxGHz ? `/${fmtNum(a.cpuMaxGHz, 1)}` : ''} GHz`,
    memMB: `${fmtNum(a.usedGB, 1)}/${fmtNum(a.totalGB, 1)} GB`,
    ioMB: fmtIo(a.apps.reduce((n, i) => n + (i.ioMB ?? 0), 0)),
  }
  const dicPct: Partial<Record<SortKey, string>> = {
    cpu: a.cpuGHz === null ? '' : ` · ${fmtCpu(a.cpu)}`,
    memMB: a.totalGB > 0 ? ` · ${fmtNum((100 * a.usedGB) / a.totalGB)}%` : '',
  }

  const ask = (i: AppItem) => {
    setApp(i)
    setStep('ask')
    setNote('')
    setDone(null)
    setAsk(true)
  }
  const run = (strMethod: 'apps.close' | 'apps.kill' | 'apps.restartShell') => {
    if (!objApp) return
    setStep('busy')
    call<AppCloseResult>(strMethod, { name: objApp.name })
      .then((r) => {
        if (r.left === 0) {
          setDone({ level: 'good', text: strMethod === 'apps.restartShell' ? 'Đã khởi động lại taskbar.' : `Đã tắt ${objApp.title}.` })
          setAsk(false)
        } else if (r.denied || strMethod !== 'apps.close') {
          setDone({ level: 'warning', text: `${objApp.title} còn ${r.left} tiến trình chưa tắt được, có thể đang chạy quyền admin. Mở Task Manager để tắt.` })
          setAsk(false)
        } else {
          setNote(r.hadWindow ? `Còn ${r.left} tiến trình chưa tắt. Có thể app đang hỏi lưu file, hoặc còn chạy ẩn ở khay.` : 'App này chạy ẩn, không có cửa sổ để đóng nhẹ nhàng.')
          setStep('stuck')
        }
      })
      .catch((objErr: Error) => {
        setDone({ level: 'warning', text: objErr.message })
        setAsk(false)
      })
      .finally(() => refresh())
  }
  const boolShell = objApp?.action === 'restart'

  return (
    <div className="space-y-4">
      <PageHeader title="App đang chạy" description={strGpu} />
      {objDone && <Notice level={objDone.level}>{objDone.text}</Notice>}

      <div className="flex flex-wrap items-center gap-3">
        <label className="flex h-9 w-72 items-center gap-2 rounded-lg border border-input bg-card px-3 focus-within:ring-2 focus-within:ring-ring/50">
          <Search className="size-4 text-muted-foreground" aria-hidden />
          <input type="search" aria-label="Tìm app" placeholder="Tìm app" value={strFind} onChange={(e) => setFind(e.target.value)} className="min-w-0 flex-1 bg-transparent text-sm outline-none placeholder:text-muted-foreground" />
        </label>
        <Segmented label="Loại app" value={intKind} onChange={setKind} options={[{ value: 0, label: 'Tất cả' }, { value: 1, label: 'App của anh' }, { value: 2, label: 'Windows' }]} />
        <span className="text-xs text-muted-foreground">{lst.length} app · {lstFrozen ? 'đang giữ thứ tự khi rê chuột' : 'cập nhật mỗi 3 giây'}</span>
      </div>

      <Card className="py-0">
        <CardContent className="px-0">
          <table className="w-full table-fixed text-sm">
            <thead className="border-b text-xs text-muted-foreground">
              <tr>
                {COLS.map((c) => {
                  const boolOn = sort.key === c.key
                  const Arrow = (c.key === 'title') !== sort.flip ? ArrowUp : ArrowDown
                  return (
                    <th key={c.key} aria-sort={boolOn ? (Arrow === ArrowUp ? 'ascending' : 'descending') : 'none'} className={cn('font-medium', c.key === 'title' ? 'text-left' : cn('text-right', c.key === 'ioMB' ? 'w-32' : 'w-40'))}>
                      <button type="button" onClick={() => setSort({ key: c.key, flip: boolOn && !sort.flip })} className={cn('inline-flex flex-col gap-0.5 px-4 py-2.5 whitespace-nowrap hover:text-foreground', c.key === 'title' ? 'items-start' : 'items-end', boolOn && 'text-foreground')}>
                        <span className="text-base font-semibold text-foreground tabular-nums">{dicTotal[c.key]}</span>
                        <span className="inline-flex items-center gap-1">{c.label}{dicPct[c.key]}{boolOn && <Arrow className="size-3" aria-hidden />}</span>
                      </button>
                    </th>
                  )
                })}
                <th className="w-40"><span className="sr-only">Tắt app</span></th>
              </tr>
            </thead>
            <tbody onMouseEnter={() => setFrozen(lst.map((i) => i.name))} onMouseLeave={() => setFrozen(null)} className="tabular-nums">
              {lst.map((i) => {
                const boolOpen = i.name === strOpen
                return (
                  <Fragment key={i.name}>
                    <tr className={cn('border-b last:border-0 hover:bg-muted/40', boolOpen && 'bg-muted/40')}>
                      <td className="p-0">
                        <button type="button" aria-expanded={boolOpen} onClick={() => setOpenApp(boolOpen ? '' : i.name)} className="flex w-full items-center gap-2.5 px-4 py-2 text-left">
                          <ChevronRight className={cn('size-4 shrink-0 text-muted-foreground transition-transform', boolOpen && 'rotate-90')} aria-hidden />
                          <AppIcon name={i.name} />
                          <span className="truncate font-medium" title={`${i.title} (${i.name})`}>{i.title}</span>
                          {i.count > 1 && <span className="shrink-0 text-xs text-muted-foreground">{i.count}</span>}
                          {i.gpu && <Badge variant="outline" className="shrink-0">Card rời</Badge>}
                        </button>
                      </td>
                      <Num dim={!i.cpu}>{fmtCpu(i.cpu)}</Num>
                      <Num>{fmtMB(i.memMB)}</Num>
                      <Num dim={(i.ioMB ?? 0) < 0.05}>{fmtIo(i.ioMB)}</Num>
                      <td className="px-4 text-right">
                        {i.action ? (
                          <Button variant="outline" size="sm" aria-label={`${i.action === 'restart' ? 'Khởi động lại' : 'Tắt'} ${i.title}`} onClick={() => ask(i)}>{i.action === 'restart' ? 'Khởi động lại' : 'Tắt'}</Button>
                        ) : (
                          <span title={i.reason ?? undefined} className="inline-flex h-7 items-center pr-3"><Lock className="size-3.5 text-muted-foreground" aria-label={`Không tắt được: ${i.reason ?? ''}`} /></span>
                        )}
                      </td>
                    </tr>
                    {boolOpen && <Detail item={i} />}
                  </Fragment>
                )
              })}
            </tbody>
          </table>
          {lst.length === 0 && <p className="py-12 text-center text-sm text-muted-foreground">Không có app nào khớp</p>}
        </CardContent>
      </Card>

      <AlertDialog.Root open={boolAsk} onOpenChange={(v) => step !== 'busy' && setAsk(v)}>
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
    </div>
  )
}

function AppIcon({ name }: { name: string }) {
  const strIcon = dicIcon.get(name)
  return strIcon ? <img src={`data:image/png;base64,${strIcon}`} alt="" className="size-5 shrink-0" /> : <AppWindow className="size-5 shrink-0 text-muted-foreground" aria-hidden />
}

const Num = ({ dim, children }: { dim?: boolean; children: ReactNode }) => <td className={cn('px-4 text-right', dim && 'text-muted-foreground')}>{children}</td>

/** Từng tiến trình + nơi cài + lý do bị khoá */
function Detail({ item: i }: { item: AppItem }) {
  return (
    <>
      <tr className="bg-muted/20 text-xs text-muted-foreground">
        <td colSpan={5} className="space-y-0.5 py-2 pr-4 pl-[4.25rem]">
          {i.path && <div className="break-all select-text">{i.path}</div>}
          {i.reason && <div>Không tắt từ đây: {i.reason}</div>}
          {!i.procs && <div>Đang đọc…</div>}
        </td>
      </tr>
      {i.procs?.map((p) => (
        <tr key={p.pid} className="bg-muted/20 text-xs text-muted-foreground">
          <td className="truncate py-1.5 pl-[4.25rem]">{p.name} · PID {p.pid}</td>
          <Num>{fmtCpu(p.cpu)}</Num>
          <Num>{fmtMB(p.memMB)}</Num>
          <Num>{fmtIo(p.ioMB)}</Num>
          <td />
        </tr>
      ))}
    </>
  )
}
