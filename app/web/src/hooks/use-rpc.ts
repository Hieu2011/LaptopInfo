import { useCallback, useEffect, useRef, useState } from 'react'
import { call } from '@/lib/bridge'

interface RpcState<T> {
  data: T | null
  error: string | null
  loading: boolean
  refresh: (boolForce?: boolean) => void
  setData: (objValue: T) => void
}

/** Gọi RPC, tự lặp theo intIntervalMs (0 = không lặp); dừng khi cửa sổ ẩn/thu nhỏ. Đổi objParams → gọi lại. */
export function useRpc<T>(strMethod: string, intIntervalMs = 0, objParams?: Record<string, unknown>): RpcState<T> {
  const [data, setData] = useState<T | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [loading, setLoading] = useState(true)
  const boolBusy = useRef(false)
  const intSeq = useRef(0)
  const strParams = JSON.stringify(objParams ?? {})

  const refresh = useCallback(
    (boolForce = false) => {
      if (boolBusy.current) return
      boolBusy.current = true
      setLoading(true)
      const intMine = ++intSeq.current
      call<T>(strMethod, { ...(JSON.parse(strParams) as Record<string, unknown>), force: boolForce })
        .then((objResult) => {
          if (intMine !== intSeq.current) return // đã có kết quả mới hơn
          setData(objResult)
          setError(null)
        })
        .catch((objErr: Error) => {
          if (intMine === intSeq.current) setError(objErr.message)
        })
        .finally(() => {
          if (intMine !== intSeq.current) return
          boolBusy.current = false
          setLoading(false)
        })
    },
    [strMethod, strParams],
  )

  useEffect(() => {
    boolBusy.current = false
    refresh()
    if (intIntervalMs <= 0) return
    const intTimer = window.setInterval(() => {
      if (!document.hidden) refresh()
    }, intIntervalMs)
    const fnVisible = () => {
      if (!document.hidden) refresh()
    }
    document.addEventListener('visibilitychange', fnVisible)
    return () => {
      window.clearInterval(intTimer)
      document.removeEventListener('visibilitychange', fnVisible)
    }
  }, [refresh, intIntervalMs])

  /** Ghi đè bằng kết quả vừa nhận từ lệnh ghi; lần đọc đang bay sẽ bị bỏ */
  const override = useCallback((objValue: T) => {
    intSeq.current++
    boolBusy.current = false
    setLoading(false)
    setError(null)
    setData(objValue)
  }, [])

  return { data, error, loading, refresh, setData: override }
}
