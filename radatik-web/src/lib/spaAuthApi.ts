import type { AuthUser, UserRole } from '../types'
import { mvcBaseUrl } from './mvcBaseUrl'

export function spaAuthLoginUrl(): string {
  return `${mvcBaseUrl()}/api/spa-auth/login`
}

export function spaAuthLogoutUrl(): string {
  return `${mvcBaseUrl()}/api/spa-auth/logout`
}

export function spaAuthMeUrl(): string {
  return `${mvcBaseUrl()}/api/spa-auth/me`
}

export function spaAuthCsrfUrl(): string {
  return `${mvcBaseUrl()}/api/spa-auth/csrf`
}

export type SpaLoginCandidate = {
  clientId: number
  displayName?: string
  portalUserName?: string
  pppoeUserName?: string
  networkName?: string
  companyName?: string
  profileName?: string
  expiration?: string
}

export type SpaLoginResult =
  | {
      ok: true
      user: { id: string; email: string; fullName: string; role: UserRole }
      needsTwoFactorSetup?: boolean
      setupUrl?: string | null
    }
  | {
      ok: false
      message?: string
      requiresTwoFactor?: boolean
      setupUrl?: string
      requiresSubscriptionPick?: boolean
      candidates?: SpaLoginCandidate[]
    }

async function fetchCsrfToken(): Promise<string | null> {
  try {
    const res = await fetch(spaAuthCsrfUrl(), {
      method: 'GET',
      headers: { Accept: 'application/json' },
      credentials: 'include',
    })
    if (!res.ok) {
      return null
    }
    const raw = (await res.json()) as { token?: unknown }
    return typeof raw.token === 'string' && raw.token ? raw.token : null
  } catch {
    return null
  }
}

function parseCandidates(raw: unknown): SpaLoginCandidate[] | undefined {
  if (!raw || typeof raw !== 'object' || !('candidates' in raw)) {
    return undefined
  }
  const list = (raw as { candidates?: unknown }).candidates
  if (!Array.isArray(list)) {
    return undefined
  }
  const out: SpaLoginCandidate[] = []
  for (const item of list) {
    if (!item || typeof item !== 'object') continue
    const row = item as Record<string, unknown>
    const clientId = typeof row.clientId === 'number' ? row.clientId : Number(row.clientId)
    if (!Number.isFinite(clientId) || clientId <= 0) continue
    out.push({
      clientId,
      displayName: typeof row.displayName === 'string' ? row.displayName : undefined,
      portalUserName: typeof row.portalUserName === 'string' ? row.portalUserName : undefined,
      pppoeUserName: typeof row.pppoeUserName === 'string' ? row.pppoeUserName : undefined,
      networkName: typeof row.networkName === 'string' ? row.networkName : undefined,
      companyName: typeof row.companyName === 'string' ? row.companyName : undefined,
      profileName: typeof row.profileName === 'string' ? row.profileName : undefined,
      expiration: typeof row.expiration === 'string' ? row.expiration : undefined,
    })
  }
  return out.length > 0 ? out : undefined
}

export async function loginWithDatabase(
  userName: string,
  password: string,
  selectedClientId?: number,
): Promise<SpaLoginResult> {
  const csrf = await fetchCsrfToken()
  if (!csrf) {
    return { ok: false, message: 'تعذر تجهيز حماية النموذج. حدّث الصفحة وحاول مجدداً.' }
  }

  let res: Response
  try {
    res = await fetch(spaAuthLoginUrl(), {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        Accept: 'application/json',
        'X-CSRF-TOKEN': csrf,
      },
      credentials: 'include',
      body: JSON.stringify({
        userName,
        password,
        ...(selectedClientId && selectedClientId > 0 ? { selectedClientId } : {}),
      }),
    })
  } catch {
    return { ok: false, message: 'networkError' }
  }

  let raw: unknown
  try {
    raw = await res.json()
  } catch {
    return { ok: false, message: 'badResponse' }
  }

  if (
    raw &&
    typeof raw === 'object' &&
    'ok' in raw &&
    (raw as { ok: unknown }).ok === true &&
    'user' in raw &&
    typeof (raw as { user: unknown }).user === 'object' &&
    (raw as { user: { id?: unknown } }).user !== null
  ) {
    const u = (raw as { user: Record<string, unknown> }).user
    const id = typeof u.id === 'string' ? u.id : ''
    const email = typeof u.email === 'string' ? u.email : ''
    const fullName = typeof u.fullName === 'string' ? u.fullName : ''
    const role = u.role as UserRole
    if (id && role) {
      return { ok: true, user: { id, email, fullName, role } }
    }
  }

  const failure = raw as {
    message?: unknown
    requiresTwoFactor?: unknown
    setupUrl?: unknown
    requiresSubscriptionPick?: unknown
  }
  const message = typeof failure.message === 'string' ? failure.message : undefined
  const requiresTwoFactor = failure.requiresTwoFactor === true
  const setupUrl = typeof failure.setupUrl === 'string' ? failure.setupUrl : undefined
  const requiresSubscriptionPick = failure.requiresSubscriptionPick === true
  const candidates = parseCandidates(raw)

  if (requiresTwoFactor && setupUrl) {
    window.location.assign(setupUrl)
  }

  if (requiresSubscriptionPick && candidates) {
    return { ok: false, message, requiresSubscriptionPick: true, candidates }
  }

  if (!res.ok && message) {
    return { ok: false, message, requiresTwoFactor, setupUrl }
  }

  return { ok: false, message: message ?? (res.status === 401 ? 'invalidCredentials' : 'badResponse') }
}

export function mapLoginUser(data: { id: string; email: string; fullName: string; role: UserRole }): AuthUser {
  return {
    id: data.id,
    email: data.email,
    fullName: data.fullName,
    role: data.role,
  }
}

export async function logoutSpaSession(): Promise<void> {
  try {
    const csrf = await fetchCsrfToken()
    await fetch(spaAuthLogoutUrl(), {
      method: 'POST',
      headers: csrf ? { 'X-CSRF-TOKEN': csrf, Accept: 'application/json' } : { Accept: 'application/json' },
      credentials: 'include',
    })
  } catch (error) {
    console.warn('Failed to call SPA logout endpoint.', error)
  }
}

export async function getCurrentSpaUser(): Promise<AuthUser | null> {
  try {
    const res = await fetch(spaAuthMeUrl(), {
      method: 'GET',
      headers: { Accept: 'application/json' },
      credentials: 'include',
    })

    if (!res.ok) {
      return null
    }

    const raw = (await res.json()) as unknown
    if (
      raw &&
      typeof raw === 'object' &&
      'ok' in raw &&
      (raw as { ok: unknown }).ok === true &&
      'user' in raw
    ) {
      const mapped = mapLoginUser((raw as { user: { id: string; email: string; fullName: string; role: UserRole } }).user)
      return mapped
    }
  } catch (error) {
    console.warn('Failed to validate current SPA session.', error)
  }

  return null
}
