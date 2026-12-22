import { useCallback, useEffect, useRef, useState } from 'react'
import { call } from '@/lib/bridge'

interface RpcState<T> {
  data: T | null
  error: string | null
  loading: boolean
  refresh: (boolForce?: boolean) => void
}

/** Gọi RPC, tự lặp theo intIntervalMs (0 = không lặp); dừng khi cửa sổ ẩn/thu nhỏ. */
export function useRpc<T>(strMethod: string, intIntervalMs = 0): RpcState<T> {
  const [data, setData] = useState<T | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [loading, setLoading] = useState(true)
  const boolBusy = useRef(false)

  const refresh = useCallback(
    (boolForce = false) => {
      if (boolBusy.current) return
      boolBusy.current = true
      setLoading(true)
      call<T>(strMethod, { force: boolForce })
        .then((objResult) => {
          setData(objResult)
          setError(null)
        })
        .catch((objErr: Error) => setError(objErr.message))
        .finally(() => {
          boolBusy.current = false
          setLoading(false)
        })
    },
    [strMethod],
  )

  useEffect(() => {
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

  return { data, error, loading, refresh }
}
