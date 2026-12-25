/** توقيت موحّد لكل أدوار SPA: Asia/Damascus */
export const DAMASCUS_TIME_ZONE = 'Asia/Damascus'

function toDate(value: string | number | Date | null | undefined): Date | null {
  if (value == null || value === '') return null
  const d = value instanceof Date ? value : new Date(value)
  return Number.isNaN(d.getTime()) ? null : d
}

export function formatDamascus(
  value: string | number | Date | null | undefined,
  options?: Intl.DateTimeFormatOptions
): string {
  const d = toDate(value)
  if (!d) return ''
  try {
    return new Intl.DateTimeFormat('en-GB', {
      timeZone: DAMASCUS_TIME_ZONE,
      year: 'numeric',
      month: '2-digit',
      day: '2-digit',
      hour: '2-digit',
      minute: '2-digit',
      hour12: false,
      ...options,
    }).format(d)
  } catch {
    return d.toISOString()
  }
}

export function formatDamascusDateTime(
  value: string | number | Date | null | undefined,
  withSeconds = false
): string {
  return formatDamascus(value, {
    second: withSeconds ? '2-digit' : undefined,
  })
}

export function formatDamascusTime(
  value: string | number | Date | null | undefined,
  withSeconds = false
): string {
  return formatDamascus(value, {
    year: undefined,
    month: undefined,
    day: undefined,
    second: withSeconds ? '2-digit' : undefined,
  })
}

export function formatDamascusDate(value: string | number | Date | null | undefined): string {
  return formatDamascus(value, {
    hour: undefined,
    minute: undefined,
    second: undefined,
  })
}
