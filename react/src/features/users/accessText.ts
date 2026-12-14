import type { AccessPreview, AccessSummary } from './accessApi'

const kinds: [keyof AccessSummary, string, string][] = [
  ['operators', 'operator', 'operators'],
  ['leases', 'lease', 'leases'],
  ['routes', 'route', 'routes'],
  ['batteries', 'battery', 'batteries'],
  ['foremen', 'foreman', 'foremen'],
  ['superintendents', 'superintendent', 'superintendents'],
  ['areaOffices', 'area office', 'area offices'],
  ['engineers', 'engineer', 'engineers'],
  ['wellGroups', 'well group', 'well groups'],
  ['statuses', 'status', 'statuses'],
  ['wells', 'well', 'wells'],
]

export const nothingAssigned = 'Limited: nothing assigned'

/** What a user can see, in a few words: "Everything", or what they are limited to by kind. */
export function accessSummaryText(summary: AccessSummary | undefined): string {
  if (!summary?.isLimited) {
    return 'Everything'
  }

  const parts = kinds
    .map(([field, one, many]) => [summary[field] as number, one, many] as const)
    .filter(([count]) => count > 0)
    .map(([count, one, many]) => `${count} ${count === 1 ? one : many}`)
  return parts.length === 0 ? nothingAssigned : `Limited: ${parts.join(', ')}`
}

const counted = (count: number, one: string, many: string) => (count === 0 ? `no ${many}` : `${count} ${count === 1 ? one : many}`)

export function previewText(preview: AccessPreview): string {
  return `This reaches ${counted(preview.wells, 'well', 'wells')} and ${counted(preview.batteries, 'battery', 'batteries')}.`
}
