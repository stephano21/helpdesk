import { createContext, useCallback, useContext, useEffect, useMemo, useState } from 'react'
import type { ReactNode } from 'react'
import { api, readSession, writeSession, type StoredSession } from './api'
import type { AuthResponse, CompanyRole } from './types'

interface AuthContextValue {
  session: StoredSession | null
  role: CompanyRole | null
  activeCompany: AuthResponse['companies'][number] | null
  isTechnician: boolean
  isCompanyAdmin: boolean
  login: (email: string, password: string) => Promise<void>
  logout: () => Promise<void>
  switchCompany: (companyId: string) => Promise<void>
  refreshProfile: () => void
}

const AuthContext = createContext<AuthContextValue | null>(null)

export function AuthProvider({ children }: { children: ReactNode }) {
  const [session, setSession] = useState<StoredSession | null>(() => readSession())

  const persist = useCallback((data: AuthResponse) => {
    const next: StoredSession = {
      accessToken: data.accessToken,
      refreshToken: data.refreshToken,
      expiresAt: data.expiresAt,
      user: data.user,
      companies: data.companies,
      activeCompanyId: data.activeCompanyId,
    }
    writeSession(next)
    setSession(next)
  }, [])

  const login = useCallback(async (email: string, password: string) => {
    const { data } = await api.post<AuthResponse>('/auth/login', { email, password })
    persist(data)
  }, [persist])

  const logout = useCallback(async () => {
    const current = readSession()
    if (current?.refreshToken) {
      await api.post('/auth/logout', { refreshToken: current.refreshToken }).catch(() => undefined)
    }
    writeSession(null)
    setSession(null)
  }, [])

  const switchCompany = useCallback(async (companyId: string) => {
    const { data } = await api.post<AuthResponse>('/auth/switch-company', { companyId })
    persist(data)
  }, [persist])

  const refreshProfile = useCallback(() => setSession(readSession()), [])

  const activeCompany = useMemo(
    () => session?.companies.find((c) => c.id === session.activeCompanyId) ?? null,
    [session],
  )

  // El color de la empresa activa tiñe todo el sistema: nunca se duda de dónde se está trabajando.
  useEffect(() => {
    document.documentElement.style.setProperty('--brand', activeCompany?.primaryColor ?? '#1f3a93')
  }, [activeCompany])

  const role = activeCompany?.role ?? null
  const value: AuthContextValue = {
    session,
    role,
    activeCompany,
    isTechnician: Boolean(session?.user.isSuperAdmin) || role === 'Technician' || role === 'CompanyAdmin',
    isCompanyAdmin: Boolean(session?.user.isSuperAdmin) || role === 'CompanyAdmin',
    login,
    logout,
    switchCompany,
    refreshProfile,
  }

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>
}

export function useAuth() {
  const context = useContext(AuthContext)
  if (!context) throw new Error('useAuth debe usarse dentro de AuthProvider')
  return context
}
