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

export interface ModeSetting {
  mode: number
  name: string
  /** -1 = giữ như Windows đang để */
  boost: number
  winPower: number
  /** 0 = theo mặc định của hãng */
  watt: number
}

export interface Preset {
  slot: number
  name: string
  mode: number
  /** -1 giữ nguyên, 0 Standard, 1 Eco */
  eco: number
  /** 0 = giữ nguyên */
  hz: number
  /** -1 giữ nguyên, 0 theo hãng, 1 mát hơn, 2 tự chỉnh */
  gpuLimit: number
}

export interface ControlInfo {
  supported: boolean
  enabled: boolean
  gHelperRunning: boolean
  gHelperFound: boolean
  agentRunning: boolean
  canControl: boolean
  ac: boolean
  mode: number
  chargeLimit: number
  chargeFull: boolean
  keyboard: number
  keyboardTimeout: number
  keyboardEffect: number
  keyboardColor: string
  fnLock: boolean
  fnLockOk: boolean
  overdrive: boolean | null
  screenHz: number | null
  screenHzList: number[]
  eco: boolean | null
  gpuPower: 'off' | 'sleep' | 'on'
  gpuProblem: number
  gpuBlock: string | null
  /** 0 tắt, 1 rút sạc về Eco, 2 Optimized */
  autoEco: number
  gpuLimitOk: boolean
  gpuLimit: number
  gpuLimitW: number
  gpuLimitC: number
  gpuNowW: number | null
  gpuNowC: number | null
  kbdBoot: boolean
  kbdSleep: boolean
  kbdShutdown: boolean
  hzAuto: boolean
  hzAc: number
  hzDc: number
  colorOk: boolean
  color: number
  presets: Preset[]
  /** chế độ nhanh đang khớp với máy, -1 = không có */
  presetNow: number
  modes: ModeSetting[]
  currentBoost: number
  currentWinPower: number
  minWatt: number
  maxWatt: number
}

export interface LivePoint {
  time: string
  ac: boolean
  cpuW: number | null
  gpuW: number | null
  restW: number
  chargeW: number
  dischargeW: number
  wallW: number
  cpuC: number | null
  gpuC: number | null
  cpuLoad: number | null
  dgpu: 'off' | 'sleep' | 'on'
}

export interface DayPoint {
  time: string
  wallW: number | null
  cpuC: number | null
  gpuC: number | null
}

export interface TodayInfo {
  kwh: number
  cost: number
  workCost: number
  hours: number
  points: DayPoint[]
  agentRunning: boolean
  restLearned: boolean
}

export interface AppItem {
  name: string
  title: string
  count: number
  cpu: number | null
  memMB: number
  /** MB đọc + ghi mỗi giây */
  ioMB: number | null
  /** false = Windows và dịch vụ nền */
  mine: boolean
  /** Đang giữ card rời */
  gpu: boolean
  /** null = khoá, xem reason */
  action: 'close' | 'restart' | null
  reason: string | null
  path: string | null
  /** Chỉ có với app đang mở xem chi tiết */
  procs: AppProc[] | null
}

export interface AppProc {
  pid: number
  name: string
  cpu: number | null
  memMB: number
  ioMB: number | null
}

export interface AppsInfo {
  cpu: number | null
  /** Xung trung bình cả máy, null khi chưa đọc được */
  cpuGHz: number | null
  cpuMaxGHz: number | null
  usedGB: number
  totalGB: number
  gpuState: 'off' | 'sleep' | 'on'
  apps: AppItem[]
}

export interface AppPeak {
  name: string
  title: string
  value: number
}

export interface AppsAt {
  time: string
  memPct: number | null
  cpu: AppPeak[]
  mem: AppPeak[]
}

export interface AppCloseResult {
  /** số tiến trình còn chạy */
  left: number
  hadWindow: boolean
  denied: boolean
}

export interface ReportDay {
  date: string
  hours: number
  batteryHours: number
  kwh: number
  cost: number
  workCost: number
  homeCost: number
  avgW: number
  maxW: number
  avgCpuC: number | null
  maxCpuC: number | null
  maxGpuC: number | null
  dgpuHours: number
}

export interface Tariff {
  tier: number
  range: string
  price: number
}

export interface ReportInfo {
  days: ReportDay[]
  kwh: number
  cost: number
  workCost: number
  homeCost: number
  hours: number
  avgCostPerDay: number
  pricePerKwh: number
  tier: number
  /** 0 = tự tính theo ngày */
  vat: number
  vatNow: number
  tariffs: Tariff[]
  tariffFrom: string
  agentRunning: boolean
}

export interface CleanItem {
  id: string
  name: string
  note: string
  bytes: number
  files: number
  suggested: boolean
  blocked: string | null
}

export interface CleanResult {
  id: string
  name: string
  freedBytes: number
  deletedFiles: number
  skippedFiles: number
}

export interface MaintItem {
  id: string
  title: string
  hint: string
  days: number
  lastDate: string | null
  dueDate: string
  daysLeft: number
  auto: boolean
}

export interface DriverInfo {
  name: string
  version: string
  date: string | null
}

export interface MaintInfo {
  items: MaintItem[]
  biosVersion: string | null
  biosDate: string | null
  drivers: DriverInfo[]
}

/** % quạt tại 8 mốc nhiệt độ */
export interface FanLine {
  factory: number[]
  cooler: number[]
  custom: number[]
  min: number[]
}

export interface FanMode {
  mode: number
  name: string
  /** 0 theo hãng, 1 mát hơn, 2 tự chỉnh */
  kind: number
  cpu: FanLine
  gpu: FanLine
}

export interface FanInfo {
  supported: boolean
  canControl: boolean
  /** phần chạy nền đang canh quạt */
  guarded: boolean
  locked: boolean
  mode: number
  temps: number[]
  modes: FanMode[]
  cpuC: number | null
  gpuC: number | null
  cpuRpm: number | null
  gpuRpm: number | null
}
