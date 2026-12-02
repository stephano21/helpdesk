import { useState } from 'react'
import { Link } from 'react-router-dom'
import { useQuery } from '@tanstack/react-query'
import { Pencil, Plus, Search } from 'lucide-react'
import { api } from '../lib/api'
import type { Employee, EmployeeListSummary, Paged } from '../lib/types'
import { employeeStatusLabel, formatDate } from '../lib/format'
import { Badge, Button, EmptyState, Input, Loading, PageHeader, Panel } from '../components/ui'
import { EmployeeDialog } from '../components/EmployeeDialog'
import { TablePager } from '../components/TablePager'
import { ExportButton, SummaryStrip } from '../components/SummaryStrip'

export default function EmployeesPage() {
  const [search, setSearch] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(25)
  const [creating, setCreating] = useState(false)
  const [editing, setEditing] = useState<Employee | null>(null)

  const filters = { search: search || undefined }

  const employees = useQuery({
    queryKey: ['employees', filters, page, pageSize],
    queryFn: async () =>
      (await api.get<Paged<Employee>>('/employees', { params: { ...filters, page, pageSize } })).data,
  })

  // Sin la página en la clave: los totales no cambian al pasar de página.
  const summary = useQuery({
    queryKey: ['employees-summary', filters],
    queryFn: async () => (await api.get<EmployeeListSummary>('/employees/summary', { params: filters })).data,
  })

  return (
    <>
      <PageHeader
        eyebrow="Directorio"
        title="Personas"
        description="Quién trabaja en la empresa, qué equipos tiene y cuántos tickets abiertos."
        actions={
          <>
            <ExportButton endpoint="/employees/export" params={filters} disabled={summary.data?.total === 0} />
            <Button variant="primary" onClick={() => setCreating(true)}><Plus size={14} /> Agregar persona</Button>
          </>
        }
      />

      <div className="relative mb-4 max-w-md">
        <Search size={15} className="absolute left-2.5 top-1/2 -translate-y-1/2" style={{ color: 'var(--text-muted)' }} aria-hidden />
        <Input
          placeholder="Nombre, cédula, correo o área"
          value={search}
          onChange={(e) => { setSearch(e.target.value); setPage(1) }}
          style={{ paddingLeft: 30 }}
          aria-label="Buscar personas"
        />
      </div>

      <SummaryStrip
        loading={summary.isFetching}
        figures={summary.data ? [
          { label: 'Personas', value: summary.data.total },
          { label: 'Activas', value: summary.data.active },
          { label: 'De licencia', value: summary.data.onLeave },
          { label: 'Inactivas', value: summary.data.inactive },
          { label: 'Con equipos', value: summary.data.withAssets },
          { label: 'Con portal', value: summary.data.withPortalAccess },
        ] : []}
      />

      <Panel>
        {employees.isLoading ? (
          <Loading />
        ) : !employees.data || employees.data.items.length === 0 ? (
          <EmptyState
            title="No hay personas registradas"
            description="Agregue a quienes reciben equipos o abren tickets; sus datos alimentan el acta."
            action={<Button variant="primary" onClick={() => setCreating(true)}>Agregar persona</Button>}
          />
        ) : (
          <div className="overflow-x-auto">
            <table className="grid-table">
              <thead>
                <tr>
                  <th>Nombre</th><th>Cargo</th><th>Área</th><th>Contacto</th>
                  <th>Estado</th><th className="text-right">Equipos</th><th className="text-right">Tickets</th><th />
                </tr>
              </thead>
              <tbody>
                {employees.data.items.map((employee) => (
                  <tr key={employee.id}>
                    <td>
                      <Link to={`/personas/${employee.id}`} className="font-semibold hover:underline">{employee.fullName}</Link>
                      {employee.documentId && (
                        <span className="block font-mono text-[11px]" style={{ color: 'var(--text-muted)' }}>{employee.documentId}</span>
                      )}
                    </td>
                    <td>{employee.position ?? '—'}</td>
                    <td>{employee.department ?? '—'}</td>
                    <td>
                      {employee.email ?? '—'}
                      {employee.phone && <span className="block text-[12px]" style={{ color: 'var(--text-muted)' }}>{employee.phone}</span>}
                    </td>
                    <td>
                      <Badge tone={employee.status === 'Active' ? 'good' : 'neutral'}>
                        {employeeStatusLabel[employee.status]}
                      </Badge>
                      {employee.terminationDate && (
                        <span className="block text-[11px]" style={{ color: 'var(--text-muted)' }}>
                          salida {formatDate(employee.terminationDate)}
                        </span>
                      )}
                    </td>
                    <td className="text-right tabular-nums">{employee.assignedAssetsCount}</td>
                    <td className="text-right tabular-nums">{employee.openTicketsCount}</td>
                    <td className="text-right">
                      <Button onClick={() => setEditing(employee)} aria-label={`Editar a ${employee.fullName}`}>
                        <Pencil size={13} /> Editar
                      </Button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Panel>

      {employees.data && (
        <TablePager
          total={employees.data.total}
          page={employees.data.page}
          pageSize={pageSize}
          onPageChange={setPage}
          onPageSizeChange={(size) => { setPageSize(size); setPage(1) }}
          noun="personas"
          nounSingular="persona"
        />
      )}

      {creating && <EmployeeDialog onClose={() => setCreating(false)} />}
      {editing && <EmployeeDialog employee={editing} onClose={() => setEditing(null)} />}
    </>
  )
}
