export interface WorksheetPreviewSheet {
  name: string
  rowCount: number
  columnCount: number
  truncated: boolean
  cells: { row: number; column: number; text: string }[]
  merges: { row: number; column: number; rowSpan: number; columnSpan: number }[]
}
