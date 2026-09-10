import { useState } from 'react'
import { NavLink, useNavigate } from 'react-router-dom'
import type { ReactNode } from 'react'
import {
  Boxes, Cloud, FileSignature, LayoutDashboard, LifeBuoy, LogOut, Menu, Plug, Settings, Users, X, ChevronDown,
} from 'lucide-react'
import { useAuth } from '../lib/auth'
import { ThemeToggle } from './ThemeToggle'
import { roleLabel } from '../lib/format'

interface NavItem {
  to: string
  label: string
  icon: typeof Boxes
  requires?: 'technician' | 'admin'
}

const navigation: NavItem[] = [
  { to: '/', label: 'Tablero', icon: LayoutDashboard, requires: 'technician' },
  { to: '/equipos', label: 'Equipos', icon: Boxes, requires: 'technician' },
  { to: '/personas', label: 'Personas', icon: Users, requires: 'technician' },
  { to: '/actas', label: 'Actas', icon: FileSignature, requires: 'technician' },
  { to: '/inventario-digital', label: 'Inventario digital', icon: Cloud, requires: 'technician' },
  { to: '/tickets', label: 'Tickets', icon: LifeBuoy },
  { to: '/integraciones', label: 'Integraciones', icon: Plug, requires: 'admin' },
  { to: '/configuracion', label: 'Configuración', icon: Settings, requires: 'admin' },
]

export function AppShell({ children }: { children: ReactNode }) {
  const { session, activeCompany, isTechnician, isCompanyAdmin, logout, switchCompany } = useAuth()
  const navigate = useNavigate()
  const [menuOpen, setMenuOpen] = useState(false)
  const [switcherOpen, setSwitcherOpen] = useState(false)

  const visible = navigation.filter((item) =>
    item.requires === 'admin' ? isCompanyAdmin : item.requires === 'technician' ? isTechnician : true,
  )

  async function handleLogout() {
    await logout()
    navigate('/login')
  }

  async function handleSwitch(companyId: string) {
    setSwitcherOpen(false)
    await switchCompany(companyId)
    navigate(0)
  }

  return (
    <div className="min-h-screen lg:flex">
      <aside
        className={`fixed inset-y-0 left-0 z-40 flex w-[248px] flex-col transition-transform lg:static lg:translate-x-0 ${
          menuOpen ? 'translate-x-0' : '-translate-x-full'
        }`}
        style={{ background: 'var(--rail)', color: 'var(--rail-text)' }}
      >
        {/* El selector de empresa encabeza el carril: en un sistema multiempresa
            saber en qué empresa se está es la primera pregunta, no un ajuste escondido. */}
        <div className="border-b p-3" style={{ borderColor: 'rgba(255,255,255,0.08)' }}>
          <button
            type="button"
            onClick={() => setSwitcherOpen((open) => !open)}
            className="flex w-full items-center gap-3 rounded-sm px-2 py-2 text-left transition-colors hover:bg-white/5"
            aria-expanded={switcherOpen}
          >
            <span
              className="grid h-9 w-9 shrink-0 place-items-center rounded-sm font-mono text-[13px] font-bold text-white"
              style={{ background: activeCompany?.primaryColor ?? 'var(--brand)' }}
            >
              {activeCompany?.code ?? '—'}
            </span>
            <span className="min-w-0 flex-1">
              <span className="block truncate text-[13px] font-bold text-white">{activeCompany?.name ?? 'Sin empresa'}</span>
              <span className="block text-[11px]" style={{ color: 'var(--rail-muted)' }}>
                {activeCompany ? roleLabel[activeCompany.role] : '—'}
              </span>
            </span>
            <ChevronDown size={15} style={{ color: 'var(--rail-muted)' }} aria-hidden />
          </button>

          {switcherOpen && (
            <ul className="mt-1 space-y-0.5">
              {session?.companies.map((company) => (
                <li key={company.id}>
                  <button
                    type="button"
                    onClick={() => handleSwitch(company.id)}
                    className="flex w-full items-center gap-2.5 rounded-sm px-2 py-1.5 text-left text-[12px] transition-colors hover:bg-white/5"
                    style={{ color: company.id === activeCompany?.id ? '#fff' : 'var(--rail-muted)' }}
                  >
                    <span className="h-2.5 w-2.5 rounded-full" style={{ background: company.primaryColor }} />
                    {company.name}
                  </button>
                </li>
              ))}
            </ul>
          )}
        </div>

        <nav className="flex-1 overflow-y-auto p-2">
          <ul className="space-y-0.5">
            {visible.map((item) => (
              <li key={item.to}>
                <NavLink
                  to={item.to}
                  end={item.to === '/'}
                  onClick={() => setMenuOpen(false)}
                  className="flex items-center gap-2.5 rounded-sm px-2.5 py-2 text-[13px] font-medium transition-colors"
                  style={({ isActive }) => ({
                    background: isActive ? 'rgba(255,255,255,0.08)' : 'transparent',
                    color: isActive ? '#fff' : 'var(--rail-muted)',
                    boxShadow: isActive ? `inset 3px 0 0 ${activeCompany?.primaryColor ?? 'var(--brand)'}` : 'none',
                  })}
                >
                  <item.icon size={16} aria-hidden />
                  {item.label}
                </NavLink>
              </li>
            ))}
          </ul>
        </nav>

        <div className="border-t p-3" style={{ borderColor: 'rgba(255,255,255,0.08)' }}>
          <div className="mb-3">
            <ThemeToggle tone="rail" />
          </div>
          <p className="truncate text-[12px] font-semibold text-white">{session?.user.fullName}</p>
          <p className="truncate text-[11px]" style={{ color: 'var(--rail-muted)' }}>{session?.user.email}</p>
          <button
            type="button"
            onClick={handleLogout}
            className="mt-2 flex w-full items-center gap-2 rounded-sm px-2 py-1.5 text-[12px] transition-colors hover:bg-white/5"
            style={{ color: 'var(--rail-muted)' }}
          >
            <LogOut size={14} aria-hidden />
            Cerrar sesión
          </button>
        </div>
      </aside>

      {menuOpen && (
        <button
          type="button"
          aria-label="Cerrar menú"
          className="fixed inset-0 z-30 bg-black/40 lg:hidden"
          onClick={() => setMenuOpen(false)}
        />
      )}

      <div className="min-w-0 flex-1">
        <div className="flex items-center gap-3 border-b px-4 py-3 lg:hidden" style={{ borderColor: 'var(--line)', background: 'var(--panel)' }}>
          <button type="button" onClick={() => setMenuOpen((open) => !open)} aria-label="Abrir menú">
            {menuOpen ? <X size={20} /> : <Menu size={20} />}
          </button>
          <span className="font-display text-[14px] font-bold">{activeCompany?.name}</span>
        </div>

        <main className="mx-auto max-w-[1180px] px-4 py-6 lg:px-8 lg:py-8">{children}</main>
      </div>
    </div>
  )
}
