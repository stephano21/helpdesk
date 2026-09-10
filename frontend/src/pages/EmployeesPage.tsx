import { useState } from 'react'
import { Link } from 'react-router-dom'
import { useQuery } from '@tanstack/react-query'
import { Pencil, Plus, Search } from 'lucide-react'
import { api } from '../lib/api'
import type { Employee, Paged } from '../lib/types'
import { employeeStatusLabel, formatDate } from '../lib/format'
import { Badge, Button, EmptyState, Input, Loading, PageHeader, Panel } from '../components/ui'
import { EmployeeDialog } from '../components/EmployeeDialog'

export default function EmployeesPage() {
  const [search, setSearch] = useState('')
  const [page, setPage] = useState(1)
  const [creating, setCreating] = useState(false)
  const [editing, setEditing] = useState<Employee | null>(null)

  const employees = useQuery({
    queryKey: ['employees', search, page],
    queryFn: async () =>
      (await api.get<Paged<Employee>>('/employees', { params: { search: search || undefined, page, pageSize: 25 } })).data,
  })

  return (
    <>
      <PageHeader
        eyebrow="Directorio"
        title="Personas"
        description="Quién trabaja en la empresa, qué equipos tiene y cuántos tickets abiertos."
        actions={<Button variant="primary" onClick={() => setCreating(true)}><Plus size={14} /> Agregar persona</Button>}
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

      {employees.data && employees.data.totalPages > 1 && (
        <nav className="mt-3 flex items-center justify-between text-[13px]">
          <span style={{ color: 'var(--text-muted)' }}>
            {employees.data.total} personas · página {employees.data.page} de {employees.data.totalPages}
          </span>
          <div className="flex gap-2">
            <Button onClick={() => setPage((p) => Math.max(1, p - 1))} disabled={page <= 1}>Anterior</Button>
            <Button onClick={() => setPage((p) => p + 1)} disabled={page >= employees.data.totalPages}>Siguiente</Button>
          </div>
        </nav>
      )}

      {creating && <EmployeeDialog onClose={() => setCreating(false)} />}
      {editing && <EmployeeDialog employee={editing} onClose={() => setEditing(null)} />}
    </>
  )
}
