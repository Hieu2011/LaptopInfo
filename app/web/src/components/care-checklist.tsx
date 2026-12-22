import { useState } from 'react'
import { Circle, CircleAlert, CircleCheck, ListChecks } from 'lucide-react'
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card'
import { Skeleton } from '@/components/ui/skeleton'
import { fmtNum } from '@/components/status'
import { useRpc } from '@/hooks/use-rpc'
import { call } from '@/lib/bridge'
import type { CareInfo } from '@/lib/types'

type ItemState = 'done' | 'todo' | 'alert'

interface CareItem {
  id: string
  title: string
  detail: string
  state: ItemState
  /** true = anh tự tick; false = app tự dò */
  manual: boolean
}

const DRAIN_DAYS = 31
const fmtDay = (s?: string) => (s && s.length >= 10 ? `${s.slice(8, 10)}/${s.slice(5, 7)}/${s.slice(0, 4)}` : '—')
const daysAgo = (s?: string) => (s ? Math.floor((Date.now() - new Date(`${s}T00:00:00`).getTime()) / 86_400_000) : null)

function buildItems(c: CareInfo): CareItem[] {
  const intLimit = c.chargeLimit
  const boolLeak = c.powerOnline && c.percent !== null && c.percent > (intLimit ?? 60) + 2
  const intDrainAgo = daysAgo(c.done.drain30)
  return [
    {
      id: 'limit60',
      title: 'Giới hạn sạc 60%',
      detail: intLimit === null ? 'Không đọc được G-Helper' : `G-Helper đang để ${intLimit}%`,
      state: intLimit === 60 ? 'done' : 'alert',
      manual: false,
    },
    {
      id: 'noLeak',
      title: 'Không lọt sạc quá giới hạn',
      detail: !c.powerOnline ? 'Đang chạy pin' : boolLeak ? `Pin ${fmtNum(c.percent)}% > giới hạn → kéo giới hạn sang mức khác rồi về 60%` : `Pin ${fmtNum(c.percent)}% — đúng giới hạn`,
      state: boolLeak ? ((c.percent ?? 0) > 70 ? 'alert' : 'todo') : 'done',
      manual: false,
    },
    {
      id: 'plugAfterBoot',
      title: 'Mở máy rồi mới cắm sạc',
      detail: c.done.plugAfterBoot ? `Tick lần cuối ${fmtDay(c.done.plugAfterBoot)}` : 'Windows không ghi được → anh tự tick',
      state: c.done.plugAfterBoot ? 'done' : 'todo',
      manual: true,
    },
    {
      id: 'drain30',
      title: 'Mỗi tháng xả xuống ~30%',
      detail:
        intDrainAgo === null
          ? `Chưa thấy lần nào${c.recentMinPercent !== null ? ` · 7 ngày qua thấp nhất ${fmtNum(c.recentMinPercent)}%` : ''}`
          : intDrainAgo > DRAIN_DAYS
            ? `Lần cuối ${fmtDay(c.done.drain30)} (${intDrainAgo} ngày) → đến hạn xả`
            : `Lần cuối ${fmtDay(c.done.drain30)} · còn ${DRAIN_DAYS - intDrainAgo} ngày`,
      state: intDrainAgo !== null && intDrainAgo <= DRAIN_DAYS ? 'done' : 'todo',
      manual: true,
    },
    {
      id: 'travel100',
      title: 'Đi xa: sạc 100% trước ~1 tiếng, về kéo lại 60%',
      detail: c.done.travel100 ? `Lần cuối ${fmtDay(c.done.travel100)}` : 'Chỉ khi cần mang máy đi xa',
      state: c.done.travel100 ? 'done' : 'todo',
      manual: true,
    },
  ]
}

const STATE_ICON = {
  done: <CircleCheck className="size-5 text-[var(--color-good)]" />,
  todo: <Circle className="size-5 text-muted-foreground" />,
  alert: <CircleAlert className="size-5 text-[var(--color-critical)]" />,
} as const

export function CareChecklist() {
  const { data: c, error, refresh } = useRpc<CareInfo>('care.get', 30_000)
  const [strBusy, setBusy] = useState<string | null>(null)
  const [strSetError, setSetError] = useState<string | null>(null)

  const toggle = (objItem: CareItem) => {
    setBusy(objItem.id)
    call<CareInfo>('care.set', { id: objItem.id, done: objItem.state !== 'done' })
      .then(() => setSetError(null))
      .catch((objErr: Error) => setSetError(objErr.message))
      .finally(() => {
        setBusy(null)
        refresh()
      })
  }

  const lstItems = c ? buildItems(c) : []
  const intDone = lstItems.filter((i) => i.state === 'done').length

  return (
    <Card className="lg:col-span-2">
      <CardHeader>
        <CardTitle className="flex items-center gap-2"><ListChecks className="size-4" /> Giữ pin bền (theo PLAN)</CardTitle>
        <CardDescription>{strSetError ? `Lỗi lưu: ${strSetError}` : c ? `Đạt ${intDone}/${lstItems.length} · mục "Tự động" app tự dò, còn lại anh bấm để tick` : error ?? 'Đang tải…'}</CardDescription>
      </CardHeader>
      <CardContent>
        {!c ? (
          <Skeleton className="h-48 rounded-lg" />
        ) : (
          <ul className="space-y-1">
            {lstItems.map((i) => {
              const objBody = (
                <>
                  <span className="pt-0.5">{STATE_ICON[i.state]}</span>
                  <span className="min-w-0 flex-1">
                    <span className="block text-sm font-medium">{i.title}</span>
                    <span className="block text-xs text-muted-foreground">{i.detail}</span>
                  </span>
                  <span className="shrink-0 rounded-md border px-1.5 py-0.5 text-[10px] text-muted-foreground">{i.manual ? 'Tự tick' : 'Tự động'}</span>
                </>
              )
              return (
                <li key={i.id}>
                  {i.manual ? (
                    <button
                      type="button"
                      disabled={strBusy !== null}
                      onClick={() => toggle(i)}
                      className="flex w-full items-start gap-3 rounded-lg px-2 py-2 text-left hover:bg-accent disabled:opacity-60"
                    >
                      {objBody}
                    </button>
                  ) : (
                    <div className="flex items-start gap-3 px-2 py-2">{objBody}</div>
                  )}
                </li>
              )
            })}
          </ul>
        )}
      </CardContent>
    </Card>
  )
}
