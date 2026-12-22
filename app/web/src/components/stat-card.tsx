import type { ReactNode } from 'react'
import { Card, CardContent, CardDescription, CardHeader } from '@/components/ui/card'
import { StatusBadge } from '@/components/status'
import type { Level } from '@/lib/thresholds'

interface StatCardProps {
  icon: ReactNode
  title: string
  value: string
  unit?: string
  level: Level
  levelText?: string
  children?: ReactNode
}

export function StatCard({ icon, title, value, unit, level, levelText, children }: StatCardProps) {
  return (
    <Card className="gap-3">
      <CardHeader className="flex flex-row items-center justify-between gap-2">
        <CardDescription className="flex items-center gap-2 whitespace-nowrap text-sm">
          {icon}
          {title}
        </CardDescription>
        <StatusBadge level={level} text={levelText} />
      </CardHeader>
      <CardContent className="space-y-2">
        <div className="flex items-baseline gap-1">
          <span className="text-3xl font-semibold tabular-nums tracking-tight">{value}</span>
          {unit && <span className="text-sm text-muted-foreground">{unit}</span>}
        </div>
        {children}
      </CardContent>
    </Card>
  )
}
