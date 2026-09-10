import axios, { AxiosError } from 'axios'
import type { AuthResponse } from './types'

const STORAGE_KEY = 'custodia.session'

export interface StoredSession {
  accessToken: string
  refreshToken: string
  expiresAt: string
  user: AuthResponse['user']
  companies: AuthResponse['companies']
  activeCompanyId: string | null
}

export function readSession(): StoredSession | null {
  try {
    const raw = localStorage.getItem(STORAGE_KEY)
    return raw ? (JSON.parse(raw) as StoredSession) : null
  } catch {
    return null
  }
}

export function writeSession(session: StoredSession | null) {
  try {
    if (session) localStorage.setItem(STORAGE_KEY, JSON.stringify(session))
    else localStorage.removeItem(STORAGE_KEY)
  } catch {
    /* almacenamiento no disponible: la sesión vive sólo en memoria */
  }
}

export const api = axios.create({
  baseURL: import.meta.env.VITE_API_URL ?? '/api',
  headers: { 'Content-Type': 'application/json' },
})

api.interceptors.request.use((config) => {
  const session = readSession()
  if (session?.accessToken) config.headers.Authorization = `Bearer ${session.accessToken}`
  return config
})

let refreshing: Promise<string | null> | null = null

api.interceptors.response.use(
  (response) => response,
  async (error: AxiosError) => {
    const original = error.config as (typeof error.config & { _retried?: boolean }) | undefined
    const session = readSession()

    // Un 401 sobre una sesión existente se intenta salvar una sola vez con el refresh token.
    if (error.response?.status === 401 && original && !original._retried && session?.refreshToken) {
      original._retried = true
      refreshing ??= refreshSession(session.refreshToken).finally(() => {
        refreshing = null
      })

      const token = await refreshing
      if (token) {
        original.headers = original.headers ?? {}
        original.headers.Authorization = `Bearer ${token}`
        return api(original)
      }

      writeSession(null)
      if (!location.pathname.startsWith('/login')) location.assign('/login')
    }

    return Promise.reject(error)
  },
)

async function refreshSession(refreshToken: string): Promise<string | null> {
  try {
    const { data } = await axios.post<AuthResponse>(
      `${import.meta.env.VITE_API_URL ?? '/api'}/auth/refresh`,
      { refreshToken },
    )
    writeSession({
      accessToken: data.accessToken,
      refreshToken: data.refreshToken,
      expiresAt: data.expiresAt,
      user: data.user,
      companies: data.companies,
      activeCompanyId: data.activeCompanyId,
    })
    return data.accessToken
  } catch {
    return null
  }
}

/** Extrae el mensaje que la API redactó en español; si no hay, devuelve uno genérico. */
export function errorMessage(error: unknown, fallback = 'No se pudo completar la operación.'): string {
  if (axios.isAxiosError(error)) {
    const data = error.response?.data as { detail?: string; title?: string } | undefined
    return data?.detail ?? data?.title ?? error.message ?? fallback
  }
  return error instanceof Error ? error.message : fallback
}
