// Khớp record C# (camelCase) ở host/Services

export interface BatteryLive {
  remainingMWh: number | null
  fullMWh: number | null
  designMWh: number | null
  percent: number | null
  healthPercent: number | null
  cycleCount: number | null
  powerOnline: boolean
  charging: boolean
  discharging: boolean
  chargeW: number | null
  dischargeW: number | null
}

export interface BatteryHistoryPoint {
  date: string
  fullMWh: number
  designMWh: number
  healthPercent: number
  cycleCount: number
  acHours: number
  dcHours: number
}

export interface BatteryReport {
  manufacturer: string | null
  chemistry: string | null
  designMWh: number
  fullMWh: number
  cycleCount: number
  history: BatteryHistoryPoint[]
  generatedAt: string
  recentMinPercent: number | null
  recentMinDate: string | null
}

export interface CareInfo {
  chargeLimit: number | null
  percent: number | null
  powerOnline: boolean
  recentMinPercent: number | null
  recentMinDate: string | null
  /** id mục → ngày làm gần nhất (yyyy-MM-dd) */
  done: Record<string, string>
}

export interface PowerState {
  cpuPackageW: number | null
  cpuCoresW: number | null
  igpuW: number | null
}

export interface BatteryInfo {
  live: BatteryLive
  report: BatteryReport | null
  replaceEstimate: string | null
}

export interface BootInfo {
  time: string
  kind: 'full' | 'fast' | 'resume'
  fastFailed: boolean
  unclean: boolean
  firmwareSec: number | null
  windowsSec: number | null
}

export interface GpuErrorInfo {
  time: string
  code: string
}

export interface SsdInfo {
  index: number
  model: string
  letters: string
  usedPercent: number | null
  sparePercent: number | null
  tempC: number | null
  writtenTB: number | null
  powerOnHours: number | null
  unsafeShutdowns: number | null
  mediaErrors: number | null
  criticalWarning: boolean
}

export interface StartupItem {
  name: string
  source: string
  enabled: boolean
  expected: boolean
}

export interface HealthInfo {
  generatedAt: string
  days: number
  fastStartupOn: boolean | null
  boots: BootInfo[]
  gpuErrors: GpuErrorInfo[]
  ssds: SsdInfo[]
  startups: StartupItem[]
}

export interface GHelperState {
  found: boolean
  chargeLimit: number | null
  performanceMode: string | null
  gpuModeSetting: string | null
}

export interface GpuState {
  dgpuActive: boolean
  dgpuName: string | null
  dgpuStatus: string | null
  igpuName: string | null
}

export interface SensorState {
  cpuTempC: number | null
  gpuTempC: number | null
  cpuFanRpm: number | null
  gpuFanRpm: number | null
  acpiAvailable: boolean
}

export interface MemoryState {
  totalGB: number
  usedGB: number
  usedPercent: number
}

export interface DiskState {
  name: string
  label: string | null
  totalGB: number
  freeGB: number
  freePercent: number
}

export interface OverviewInfo {
  time: string
  gHelper: GHelperState
  gpu: GpuState
  sensors: SensorState
  memory: MemoryState
  cpuLoadPercent: number | null
  disks: DiskState[]
  gamesRunning: string[]
  battery: BatteryLive
  power: PowerState
}
