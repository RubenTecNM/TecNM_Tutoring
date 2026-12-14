import { http } from '../../../shared/api/http'

export interface BackupItem {
  fileName: string
  createdAt: string
  sizeBytes: number
  sizeLabel: string
  triggerType: string
  createdBy: string
  verified: boolean
  durationMs: number | null
}

export interface BackupOverview {
  scheduleLabel: string
  timeZoneId: string
  nextScheduledRunAt: string
  retentionDays: number
  directory: string
  isRunning: boolean
  lastSuccessfulBackup: BackupItem | null
  backups: BackupItem[]
}

export interface BackupRunResult {
  backup: BackupItem
  prunedCount: number
  message: string
}

export const backupsApi = {
  async getOverview(): Promise<BackupOverview> {
    const { data } = await http.get<BackupOverview>('/backups')
    return data
  },

  async runManualBackup(): Promise<BackupRunResult> {
    const { data } = await http.post<BackupRunResult>('/backups/run')
    return data
  },

  async downloadBackup(fileName: string): Promise<void> {
    const { data } = await http.get<Blob>(`/backups/${encodeURIComponent(fileName)}/download`, {
      responseType: 'blob',
    })
    const url = URL.createObjectURL(data)
    const link = document.createElement('a')
    link.href = url
    link.download = fileName
    document.body.appendChild(link)
    link.click()
    link.remove()
    URL.revokeObjectURL(url)
  },
}
