import { useEffect, useState, type ComponentType } from 'react'
import { AppSidebar, NAV_ITEMS, type PageKey } from '@/components/app-sidebar'
import { isHosted } from '@/lib/bridge'
import { AppsPage } from '@/pages/apps'
import { BatteryPage } from '@/pages/battery'
import { CleanerPage } from '@/pages/cleaner'
import { ControlPage } from '@/pages/control'
import { HealthPage } from '@/pages/health'
import { MaintenancePage } from '@/pages/maintenance'
import { OverviewPage } from '@/pages/overview'
import { RealtimePage } from '@/pages/realtime'
import { ReportsPage } from '@/pages/reports'

const PAGES: Record<PageKey, ComponentType> = {
  overview: OverviewPage,
  control: ControlPage,
  apps: AppsPage,
  battery: BatteryPage,
  health: HealthPage,
  cleaner: CleanerPage,
  realtime: RealtimePage,
  reports: ReportsPage,
  maintenance: MaintenancePage,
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

  // Bấm "App đang chạy" ở khay lúc cửa sổ đang mở
  useEffect(() => {
    const fnHash = () => setPageState(pageFromHash())
    window.addEventListener('hashchange', fnHash)
    return () => window.removeEventListener('hashchange', fnHash)
  }, [])

  const Page = PAGES[page]

  return (
    <div className="flex h-screen overflow-hidden bg-background text-foreground">
      <AppSidebar active={page} onSelect={setPage} />
      <main className="flex-1 overflow-y-auto">
        <div className="mx-auto max-w-7xl px-8 py-7">
          {!isHosted && <div className="mb-4 rounded-lg border px-4 py-2 text-sm text-muted-foreground">Đang mở ngoài app LaptopCare — không có dữ liệu.</div>}
          <Page />
        </div>
      </main>
    </div>
  )
}
