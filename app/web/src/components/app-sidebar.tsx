import { BatteryMedium, Brush, CalendarCheck, Gauge, HeartPulse, LayoutDashboard, ReceiptText, type LucideIcon } from 'lucide-react'
import { cn } from '@/lib/utils'

export type PageKey = 'overview' | 'battery' | 'health' | 'cleaner' | 'realtime' | 'reports' | 'maintenance'

interface NavItem {
  key: PageKey
  label: string
  icon: LucideIcon
  ready: boolean
}

export const NAV_ITEMS: NavItem[] = [
  { key: 'overview', label: 'Tổng quan', icon: LayoutDashboard, ready: true },
  { key: 'battery', label: 'Pin', icon: BatteryMedium, ready: true },
  { key: 'health', label: 'Sức khoẻ máy', icon: HeartPulse, ready: true },
  { key: 'cleaner', label: 'Dọn rác', icon: Brush, ready: false },
  { key: 'realtime', label: 'Nhiệt & điện', icon: Gauge, ready: false },
  { key: 'reports', label: 'Báo cáo tiền điện', icon: ReceiptText, ready: false },
  { key: 'maintenance', label: 'Bảo dưỡng', icon: CalendarCheck, ready: false },
]

export function AppSidebar({ active, onSelect }: { active: PageKey; onSelect: (key: PageKey) => void }) {
  return (
    <aside className="flex w-60 shrink-0 flex-col border-r bg-sidebar px-3 py-5">
      <div className="mb-6 flex items-center gap-2.5 px-2">
        <div className="grid size-9 place-items-center rounded-xl bg-gradient-to-br from-[#338ced] to-[#00a888] text-white shadow-lg shadow-[#338ced]/20">
          <HeartPulse className="size-5" />
        </div>
        <div>
          <div className="text-sm font-semibold leading-tight">LaptopCare</div>
          <div className="text-xs text-muted-foreground">TUF F16 · bền 10 năm</div>
        </div>
      </div>
      <nav className="flex flex-col gap-0.5">
        {NAV_ITEMS.map((objItem) => {
          const Icon = objItem.icon
          const boolActive = objItem.key === active
          return (
            <button
              key={objItem.key}
              type="button"
              onClick={() => onSelect(objItem.key)}
              className={cn(
                'group flex items-center gap-2.5 rounded-lg px-2.5 py-2 text-left text-sm transition-colors',
                boolActive ? 'bg-sidebar-accent font-medium text-sidebar-accent-foreground' : 'text-muted-foreground hover:bg-sidebar-accent/60 hover:text-foreground',
              )}
            >
              <Icon className={cn('size-4', boolActive && 'text-[#338ced]')} />
              <span className="flex-1">{objItem.label}</span>
              {!objItem.ready && <span className="rounded bg-muted px-1.5 py-0.5 text-[10px] text-muted-foreground">sắp có</span>}
            </button>
          )
        })}
      </nav>
      <div className="mt-auto px-2 text-[11px] leading-relaxed text-muted-foreground">Chỉ đọc số liệu · không chạy nền · không đổi cài đặt máy</div>
    </aside>
  )
}
