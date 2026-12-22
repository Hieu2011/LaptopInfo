import { useState } from 'react'
import { Brush, Loader2, RefreshCw } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card'
import { Skeleton } from '@/components/ui/skeleton'
import { Notice } from '@/components/controls'
import { ErrorBox, PageHeader, fmtNum } from '@/components/status'
import { useRpc } from '@/hooks/use-rpc'
import { call } from '@/lib/bridge'
import { fmtBytes } from '@/lib/format'
import { cn } from '@/lib/utils'
import type { CleanItem, CleanResult } from '@/lib/types'

const CLEAN_TIMEOUT_MS = 300_000

export function CleanerPage() {
  const { data: lstItems, error, loading, refresh } = useRpc<CleanItem[]>('cleaner.scan')
  const [lstPicked, setPicked] = useState<string[]>([])
  const [boolConfirm, setConfirm] = useState(false)
  const [boolBusy, setBusy] = useState(false)
  const [strError, setError] = useState<string | null>(null)
  const [lstResult, setResult] = useState<CleanResult[] | null>(null)

  if (error && !lstItems) return <ErrorBox message={error} />
  if (!lstItems) return <Skeleton className="h-96 rounded-xl" />

  const lstChosen = lstItems.filter((i) => lstPicked.includes(i.id) && !i.blocked && i.files > 0)
  const intBytes = lstChosen.reduce((s, i) => s + i.bytes, 0)
  const toggle = (id: string) => {
    setConfirm(false)
    setPicked((lst) => (lst.includes(id) ? lst.filter((x) => x !== id) : [...lst, id]))
  }
  const clean = () => {
    setBusy(true)
    setError(null)
    setResult(null)
    call<CleanResult[]>('cleaner.clean', { ids: lstChosen.map((i) => i.id) }, CLEAN_TIMEOUT_MS)
      .then((lst) => {
        setResult(lst)
        setPicked([])
      })
      .catch((objErr: Error) => setError(objErr.message))
      .finally(() => {
        setBusy(false)
        setConfirm(false)
        refresh()
      })
  }

  return (
    <div className="space-y-6">
      <PageHeader
        title="Dọn rác"
        description="Anh tick mục nào app mới xoá mục đó. Không đụng tới code, tài liệu, mật khẩu hay package đã cài"
        action={
          <div className="flex gap-2">
            <Button variant="outline" disabled={boolBusy} onClick={() => setPicked(lstItems.filter((i) => i.suggested && !i.blocked && i.files > 0).map((i) => i.id))}>Chọn mục nên dọn</Button>
            <Button variant="outline" disabled={loading || boolBusy} onClick={() => refresh()}><RefreshCw className={cn(loading && 'animate-spin')} /> Quét lại</Button>
          </div>
        }
      />
      {strError && <Notice level="critical">{strError}</Notice>}
      {lstResult && (
        <Notice level="good">
          <div className="font-medium">Đã dọn {fmtBytes(lstResult.reduce((s, r) => s + r.freedBytes, 0))}</div>
          {lstResult.map((r) => (
            <div key={r.id} className="text-xs text-muted-foreground">
              {r.name}: {fmtBytes(r.freedBytes)}, {fmtNum(r.deletedFiles)} file{r.skippedFiles > 0 && `, bỏ qua ${fmtNum(r.skippedFiles)} file đang mở`}
            </div>
          ))}
        </Notice>
      )}

      <Card>
        <CardHeader>
          <CardTitle className="flex items-center gap-2"><Brush className="size-4" /> Cache và file tạm</CardTitle>
          <CardDescription>Tổng {fmtBytes(lstItems.reduce((s, i) => s + i.bytes, 0))} · 1–2 tháng dọn 1 lần là đủ, dọn mỗi ngày chỉ làm máy phải tải lại</CardDescription>
        </CardHeader>
        <CardContent>
          <ul className="divide-y">
            {lstItems.map((i) => {
              const boolOff = i.blocked !== null || i.files === 0 || boolBusy
              return (
                <li key={i.id}>
                  <label className={cn('flex items-center gap-3 rounded-lg px-2 py-2.5', boolOff ? 'opacity-60' : 'cursor-pointer hover:bg-accent')}>
                    <input type="checkbox" className="size-4 accent-[#338ced]" checked={!boolOff && lstPicked.includes(i.id)} disabled={boolOff} onChange={() => toggle(i.id)} />
                    <span className="min-w-0 flex-1">
                      <span className="block text-sm font-medium">
                        {i.name}
                        {i.suggested && <span className="ml-2 rounded-md border px-1.5 py-0.5 text-[10px] font-normal text-muted-foreground">nên dọn</span>}
                      </span>
                      <span className="block text-xs text-muted-foreground">{i.blocked ?? i.note}</span>
                    </span>
                    <span className="text-right tabular-nums">
                      <span className="block text-sm font-medium">{i.files === 0 ? 'Trống' : fmtBytes(i.bytes)}</span>
                      {i.files > 0 && <span className="block text-xs text-muted-foreground">{fmtNum(i.files)} file</span>}
                    </span>
                  </label>
                </li>
              )
            })}
          </ul>
        </CardContent>
      </Card>

      <div className="flex flex-wrap items-center justify-end gap-3">
        <span className="text-sm text-muted-foreground">{lstChosen.length === 0 ? 'Chưa chọn mục nào' : `Đã chọn ${lstChosen.length} mục, ${fmtBytes(intBytes)}`}</span>
        {boolConfirm ? (
          <>
            <span className="text-sm">Xoá hẳn, không khôi phục được. Anh chắc chưa?</span>
            <Button variant="outline" disabled={boolBusy} onClick={() => setConfirm(false)}>Thôi</Button>
            <Button variant="destructive" disabled={boolBusy || lstChosen.length === 0} onClick={clean}>{boolBusy && <Loader2 className="animate-spin" />} Xoá {fmtBytes(intBytes)}</Button>
          </>
        ) : (
          <Button disabled={lstChosen.length === 0 || boolBusy} onClick={() => setConfirm(true)}>Dọn mục đã chọn</Button>
        )}
      </div>
    </div>
  )
}
