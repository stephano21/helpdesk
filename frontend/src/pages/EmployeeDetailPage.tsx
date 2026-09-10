import { useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ArrowLeft, FileText, KeyRound, Pencil, UserMinus, UserPlus } from 'lucide-react'
import { api, errorMessage } from '../lib/api'
import type { Assignment, CompanyRole, Employee, Paged, TicketListItem } from '../lib/types'
import {
  assetConditionLabel, assignmentStatusLabel, employeeStatusLabel, formatDate,
  ticketPriorityLabel, ticketStatusLabel,
} from '../lib/format'
import { Badge, Button, EmptyState, ErrorNote, Eyebrow, Field, Input, Loading, PageHeader, Panel, Tag } from '../components/ui'
import { Combobox, optionsFrom } from '../components/Combobox'
import { roleLabel } from '../lib/format'
import { EmployeeDialog } from '../components/EmployeeDialog'
import { useAuth } from '../lib/auth'

export default function EmployeeDetailPage() {
  const { id = '' } = useParams()
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const { isCompanyAdmin } = useAuth()
  const [editing, setEditing] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [dandoAcceso, setDandoAcceso] = useState(false)

  const employee = useQuery({
    queryKey: ['employee', id],
    queryFn: async () => (await api.get<Employee>(`/employees/${id}`)).data,
  })

  const assignments = useQuery({
    queryKey: ['employee-assets', id],
    queryFn: async () => (await api.get<Assignment[]>(`/employees/${id}/assets`, { params: { includeHistory: true } })).data,
  })

  const tickets = useQuery({
    queryKey: ['employee-tickets', id],
    queryFn: async () =>
      (await api.get<Paged<TicketListItem>>('/tickets', { params: { requesterEmployeeId: id, pageSize: 10 } })).data.items,
  })

  const revokeAccess = useMutation({
    mutationFn: async () => api.delete(`/employees/${id}/portal-access`),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['employee', id] }),
    onError: (cause) => setError(errorMessage(cause, 'No se pudo quitar el acceso.')),
  })

  const deactivate = useMutation({
    mutationFn: async () => api.delete(`/employees/${id}`),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['employees'] })
      navigate('/personas')
    },
    onError: (cause) => setError(errorMessage(cause, 'No se pudo dar de baja a la persona.')),
  })

  if (employee.isLoading || !employee.data) return <Loading />
  const person = employee.data
  const active = assignments.data?.filter((a) => a.status === 'Active') ?? []
  const past = assignments.data?.filter((a) => a.status !== 'Active') ?? []

  return (
    <>
      <Link to="/personas" className="mb-4 inline-flex items-center gap-1.5 text-[13px]" style={{ color: 'var(--text-muted)' }}>
        <ArrowLeft size={14} /> Personas
      </Link>

      <PageHeader
        eyebrow={person.department ?? 'Sin área'}
        title={person.fullName}
        description={person.position ?? undefined}
        actions={
          <>
            <Badge tone={person.status === 'Active' ? 'good' : 'neutral'}>{employeeStatusLabel[person.status]}</Badge>
            <Button onClick={() => setEditing(true)}><Pencil size={14} /> Editar</Button>
            {active.length > 0 && (
              <Link to={`/actas/nueva?tipo=devolucion&empleado=${person.id}`}><Button>Registrar devolución</Button></Link>
            )}
            <Link to={`/actas/nueva?tipo=entrega&empleado=${person.id}`}><Button variant="primary">Entregar equipos</Button></Link>
          </>
        }
      />

      {error && <div className="mb-4"><ErrorNote message={error} /></div>}

      <div className="grid gap-4 lg:grid-cols-[300px_1fr]">
        <div className="space-y-4">
          <Panel title="Datos" action={<Button onClick={() => setEditing(true)}><Pencil size={13} /> Editar</Button>}>
            <dl className="divide-y" style={{ borderColor: 'var(--line)' }}>
              <Row term="Cédula" value={person.documentId ?? '—'} />
              <Row term="Código" value={person.code ?? '—'} />
              <Row term="Área" value={person.department ?? '—'} />
              <Row term="Correo" value={person.email ?? '—'} />
              <Row term="Teléfono" value={person.phone ?? '—'} />
              <Row term="Ubicación" value={person.location ?? '—'} />
              <Row term="Ingreso" value={formatDate(person.hireDate)} />
              {person.terminationDate && <Row term="Salida" value={formatDate(person.terminationDate)} />}
              <Row
                term="Portal"
                value={person.userEmail
                  ? <span className="text-[12px]">{person.userEmail}</span>
                  : <span style={{ color: 'var(--text-muted)' }}>Sin acceso</span>}
              />
            </dl>
          </Panel>

          {isCompanyAdmin && (
            <Panel title="Acceso al sistema">
              <div className="px-4 py-4">
                {person.userEmail ? (
                  <>
                    <p className="text-[13px]">
                      Entra con <strong>{person.userEmail}</strong>.
                    </p>
                    <p className="mt-1 text-[12px]" style={{ color: 'var(--text-muted)' }}>
                      Su portal muestra los equipos que tiene y los tickets que abrió, porque la
                      cuenta está ligada a esta ficha.
                    </p>
                    <Button
                      className="mt-3 w-full"
                      variant="danger"
                      loading={revokeAccess.isPending}
                      onClick={() => {
                        if (confirm(`¿Quitar el acceso de ${person.fullName}? Su ficha, equipos y actas se conservan.`))
                          revokeAccess.mutate()
                      }}
                    >
                      <KeyRound size={14} /> Quitar acceso
                    </Button>
                  </>
                ) : (
                  <>
                    <p className="text-[13px]" style={{ color: 'var(--text-muted)' }}>
                      Esta persona no entra al sistema. Dele acceso si necesita abrir tickets o
                      consultar los equipos que tiene a su cargo.
                    </p>
                    <Button className="mt-3 w-full" onClick={() => setDandoAcceso(true)}>
                      <UserPlus size={14} /> Dar acceso al sistema
                    </Button>
                  </>
                )}
              </div>
            </Panel>
          )}

          {isCompanyAdmin && (
            <Panel title="Baja">
              <div className="px-4 py-4">
                <p className="text-[13px]" style={{ color: 'var(--text-muted)' }}>
                  Deja de aparecer en los listados y no se le puede entregar equipos. Su histórico y
                  sus actas se conservan intactos.
                </p>
                <Button
                  className="mt-3 w-full"
                  variant="danger"
                  loading={deactivate.isPending}
                  disabled={active.length > 0}
                  onClick={() => deactivate.mutate()}
                >
                  <UserMinus size={14} /> Dar de baja
                </Button>
                {active.length > 0 && (
                  <p className="mt-2 text-[12px]" style={{ color: 'var(--text-muted)' }}>
                    Primero registre la devolución de sus {active.length} equipo(s).
                  </p>
                )}
              </div>
            </Panel>
          )}
        </div>

        <div className="space-y-4">
          <Panel title={`Equipos en su poder (${active.length})`}>
            {active.length === 0 ? (
              <EmptyState title="No tiene equipos asignados" description="Al entregarle uno, aparecerá aquí junto al acta que lo respalda." />
            ) : (
              <div className="overflow-x-auto">
                <table className="grid-table">
                  <thead>
                    <tr><th>Etiqueta</th><th>Equipo</th><th>Desde</th><th>Condición</th><th>Acta</th></tr>
                  </thead>
                  <tbody>
                    {active.map((assignment) => (
                      <tr key={assignment.id}>
                        <td><Link to={`/equipos/${assignment.assetId}`}><Tag>{assignment.assetTag}</Tag></Link></td>
                        <td>{assignment.assetName}<span className="block text-[12px]" style={{ color: 'var(--text-muted)' }}>{assignment.categoryName}</span></td>
                        <td>{formatDate(assignment.assignedAt)}</td>
                        <td>{assetConditionLabel[assignment.conditionOnDelivery]}</td>
                        <td>
                          {assignment.deliveryActaId && (
                            <Link to={`/actas/${assignment.deliveryActaId}`} className="inline-flex items-center gap-1.5 text-[12px] font-semibold" style={{ color: 'var(--brand)' }}>
                              <FileText size={12} /> {assignment.deliveryActaNumber}
                            </Link>
                          )}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </Panel>

          {past.length > 0 && (
            <Panel title="Equipos que tuvo antes">
              <div className="overflow-x-auto">
                <table className="grid-table">
                  <thead>
                    <tr><th>Etiqueta</th><th>Equipo</th><th>Periodo</th><th>Estado</th><th>Actas</th></tr>
                  </thead>
                  <tbody>
                    {past.map((assignment) => (
                      <tr key={assignment.id}>
                        <td><Link to={`/equipos/${assignment.assetId}`}><Tag quiet>{assignment.assetTag}</Tag></Link></td>
                        <td>{assignment.assetName}</td>
                        <td>{formatDate(assignment.assignedAt)} → {formatDate(assignment.returnedAt)}</td>
                        <td><Badge>{assignmentStatusLabel[assignment.status]}</Badge></td>
                        <td className="space-x-2 text-[12px]">
                          {assignment.deliveryActaId && <Link to={`/actas/${assignment.deliveryActaId}`} style={{ color: 'var(--brand)' }}>{assignment.deliveryActaNumber}</Link>}
                          {assignment.returnActaId && <Link to={`/actas/${assignment.returnActaId}`} style={{ color: 'var(--brand)' }}>{assignment.returnActaNumber}</Link>}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </Panel>
          )}

          <Panel title="Tickets recientes">
            {(tickets.data?.length ?? 0) === 0 ? (
              <p className="px-4 py-8 text-center text-[13px]" style={{ color: 'var(--text-muted)' }}>Sin tickets registrados.</p>
            ) : (
              <ul className="divide-y" style={{ borderColor: 'var(--line)' }}>
                {tickets.data!.map((ticket) => (
                  <li key={ticket.id}>
                    <Link to={`/tickets/${ticket.id}`} className="flex flex-wrap items-center justify-between gap-2 px-4 py-2.5 hover:bg-[color-mix(in_oklab,var(--brand)_5%,transparent)]">
                      <span className="flex items-center gap-3">
                        <Tag>{ticket.number}</Tag>
                        <span className="text-[13px]">{ticket.subject}</span>
                      </span>
                      <span className="text-[12px]" style={{ color: 'var(--text-muted)' }}>
                        {ticketStatusLabel[ticket.status]} · {ticketPriorityLabel[ticket.priority]}
                      </span>
                    </Link>
                  </li>
                ))}
              </ul>
            )}
          </Panel>
        </div>
      </div>

      {editing && <EmployeeDialog employee={person} onClose={() => setEditing(false)} />}

      {dandoAcceso && (
        <PortalAccessDialog
          person={person}
          onClose={() => setDandoAcceso(false)}
          onSaved={() => queryClient.invalidateQueries({ queryKey: ['employee', id] })}
        />
      )}
    </>
  )
}

/**
 * Crea la cuenta con la que la persona entrará y la liga a su ficha. Si ya existe una cuenta con
 * ese correo, se enlaza en vez de crear otra: la idea es no duplicar a la misma persona.
 */
function PortalAccessDialog({ person, onClose, onSaved }: {
  person: Employee
  onClose: () => void
  onSaved: () => void
}) {
  const [form, setForm] = useState({
    email: person.email ?? '',
    password: '',
    role: 'Employee' as CompanyRole,
  })
  const [error, setError] = useState<string | null>(null)

  const grant = useMutation({
    mutationFn: async () => api.post(`/employees/${person.id}/portal-access`, form),
    onSuccess: () => { onSaved(); onClose() },
    onError: (cause) => setError(errorMessage(cause, 'No se pudo dar el acceso.')),
  })

  return (
    <div className="fixed inset-0 z-50 flex items-start justify-center overflow-y-auto bg-black/50 p-4 py-10">
      <div className="panel w-full max-w-lg">
        <header className="border-b px-5 py-4" style={{ borderColor: 'var(--line)' }}>
          <h2 className="text-[17px] font-bold">Dar acceso a {person.fullName}</h2>
          <p className="text-[12px]" style={{ color: 'var(--text-muted)' }}>
            La ficha y la cuenta quedan ligadas: no se duplica la persona. Sus equipos y actas
            siguen a nombre de esta misma ficha.
          </p>
        </header>

        <form className="grid gap-4 px-5 py-5" onSubmit={(e) => { e.preventDefault(); setError(null); grant.mutate() }}>
          <Field label="Correo con el que entrará" required hint="Si ya existe una cuenta con este correo, se enlaza a esta ficha.">
            <Input type="email" value={form.email} onChange={(e) => setForm({ ...form, email: e.target.value })} required />
          </Field>

          <Field label="Contraseña temporal" required hint="Mínimo 10 caracteres. Se le pedirá cambiarla al entrar.">
            <Input type="text" value={form.password} onChange={(e) => setForm({ ...form, password: e.target.value })} required minLength={10} />
          </Field>

          <Combobox
            label="Rol"
            hint="Empleado sólo ve su portal; técnico gestiona equipos, actas y tickets."
            value={form.role}
            onChange={(next) => setForm({ ...form, role: next as CompanyRole })}
            options={optionsFrom(roleLabel)}
          />

          {error && <ErrorNote message={error} />}

          <div className="flex justify-end gap-2">
            <Button type="button" onClick={onClose}>Cancelar</Button>
            <Button type="submit" variant="primary" loading={grant.isPending}>Dar acceso</Button>
          </div>
        </form>
      </div>
    </div>
  )
}

function Row({ term, value }: { term: string; value: React.ReactNode }) {
  return (
    <div className="flex items-start justify-between gap-4 px-4 py-2.5">
      <dt><Eyebrow>{term}</Eyebrow></dt>
      <dd className="text-right text-[13px]">{value}</dd>
    </div>
  )
}
