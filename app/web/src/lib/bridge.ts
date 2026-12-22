// RPC tới C# qua WebView2: postMessage {id, method, params} → nhận {id, result | error}

interface RpcReply {
  id: number
  result?: unknown
  error?: string
}

interface WebViewBridge {
  postMessage(objMessage: unknown): void
  addEventListener(strType: 'message', fnHandler: (objEvent: MessageEvent<RpcReply>) => void): void
}

declare global {
  interface Window {
    chrome?: { webview?: WebViewBridge }
  }
}

interface Pending {
  resolve: (objValue: unknown) => void
  reject: (objError: Error) => void
  intTimer: number
}

const TIMEOUT_MS = 30_000
const mapPending = new Map<number, Pending>()
let intSeq = 0
const objWebView = window.chrome?.webview

objWebView?.addEventListener('message', (objEvent) => {
  const objReply = objEvent.data
  const objPending = mapPending.get(objReply.id)
  if (!objPending) return
  mapPending.delete(objReply.id)
  window.clearTimeout(objPending.intTimer)
  if (objReply.error) objPending.reject(new Error(objReply.error))
  else objPending.resolve(objReply.result)
})

export const isHosted = objWebView !== undefined

export function call<T>(strMethod: string, objParams?: Record<string, unknown>, intTimeoutMs = TIMEOUT_MS): Promise<T> {
  if (!objWebView) return Promise.reject(new Error('Chỉ chạy được trong app LaptopCare'))
  const intId = ++intSeq
  return new Promise<T>((resolve, reject) => {
    const intTimer = window.setTimeout(() => {
      mapPending.delete(intId)
      reject(new Error(`Hết thời gian chờ: ${strMethod}`))
    }, intTimeoutMs)
    mapPending.set(intId, { resolve: (v) => resolve(v as T), reject, intTimer })
    objWebView.postMessage({ id: intId, method: strMethod, params: objParams ?? {} })
  })
}
