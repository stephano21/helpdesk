import { Navigate, Route, Routes } from 'react-router-dom'
import { useAuth } from './lib/auth'
import { AppShell } from './components/AppShell'
import LoginPage from './pages/LoginPage'
import DashboardPage from './pages/DashboardPage'
import AssetsPage from './pages/AssetsPage'
import AssetDetailPage from './pages/AssetDetailPage'
import EmployeesPage from './pages/EmployeesPage'
import EmployeeDetailPage from './pages/EmployeeDetailPage'
import ActasPage from './pages/ActasPage'
import ActaDetailPage from './pages/ActaDetailPage'
import NewActaPage from './pages/NewActaPage'
import DigitalAssetsPage from './pages/DigitalAssetsPage'
import TicketsPage from './pages/TicketsPage'
import TicketDetailPage from './pages/TicketDetailPage'
import NewTicketPage from './pages/NewTicketPage'
import SettingsPage from './pages/SettingsPage'
import IntegrationsPage from './pages/IntegrationsPage'
import MyDeskPage from './pages/MyDeskPage'

export default function App() {
  const { session, isTechnician } = useAuth()

  if (!session) {
    return (
      <Routes>
        <Route path="/login" element={<LoginPage />} />
        <Route path="*" element={<Navigate to="/login" replace />} />
      </Routes>
    )
  }

  return (
    <AppShell>
      <Routes>
        <Route path="/login" element={<Navigate to="/" replace />} />
        <Route path="/" element={isTechnician ? <DashboardPage /> : <MyDeskPage />} />

        <Route path="/equipos" element={<AssetsPage />} />
        <Route path="/equipos/:id" element={<AssetDetailPage />} />
        <Route path="/personas" element={<EmployeesPage />} />
        <Route path="/personas/:id" element={<EmployeeDetailPage />} />

        <Route path="/actas" element={<ActasPage />} />
        <Route path="/actas/nueva" element={<NewActaPage />} />
        <Route path="/actas/:id" element={<ActaDetailPage />} />

        <Route path="/inventario-digital" element={<DigitalAssetsPage />} />

        <Route path="/tickets" element={<TicketsPage />} />
        <Route path="/tickets/nuevo" element={<NewTicketPage />} />
        <Route path="/tickets/:id" element={<TicketDetailPage />} />

        <Route path="/configuracion" element={<SettingsPage />} />
        <Route path="/integraciones" element={<IntegrationsPage />} />

        <Route path="*" element={<Navigate to="/" replace />} />
      </Routes>
    </AppShell>
  )
}
