import { useState } from 'react'
import { Construction } from 'lucide-react'
import { AppSidebar, NAV_ITEMS, type PageKey } from '@/components/app-sidebar'
import { PageHeader } from '@/components/status'
import { isHosted } from '@/lib/bridge'
import { BatteryPage } from '@/pages/battery'
import { HealthPage } from '@/pages/health'
import { OverviewPage } from '@/pages/overview'

function ComingSoon({ page }: { page: PageKey }) {
  const objItem = NAV_ITEMS.find((i) => i.key === page)
  return (
    <div className="space-y-6">
      <PageHeader title={objItem?.label ?? ''} />
      <div className="flex flex-col items-center gap-3 rounded-xl border border-dashed py-20 text-center">
        <Construction className="size-8 text-muted-foreground" />
        <p className="text-sm text-muted-foreground">Trang này làm ở bước sau trong plan.</p>
      </div>
    </div>
  )
}

const pageFromHash = (): PageKey => {
  const strHash = window.location.hash.slice(1)
  return NAV_ITEMS.some((i) => i.key === strHash) ? (strHash as PageKey) : 'overview'
}

export default function App() {
  const [page, setPageState] = useState<PageKey>(pageFromHash)
  const setPage = (key: PageKey) => {
    window.history.replaceState(null, '', `#${key}`)
    setPageState(key)
  }

  return (
    <div className="flex h-screen overflow-hidden bg-background text-foreground">
      <AppSidebar active={page} onSelect={setPage} />
      <main className="flex-1 overflow-y-auto">
        <div className="mx-auto max-w-7xl px-8 py-7">
          {!isHosted && <div className="mb-4 rounded-lg border px-4 py-2 text-sm text-muted-foreground">Đang mở ngoài app LaptopCare — không có dữ liệu.</div>}
          {page === 'overview' ? <OverviewPage /> : page === 'battery' ? <BatteryPage /> : page === 'health' ? <HealthPage /> : <ComingSoon page={page} />}
        </div>
      </main>
    </div>
  )
}
