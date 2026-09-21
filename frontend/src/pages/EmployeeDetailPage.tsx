import { useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ArrowLeft, Building2, FileText, KeyRound, Pencil, UserMinus, UserPlus } from 'lucide-react'
import { api, errorMessage } from '../lib/api'
import type {
  Assignment, CompanyRole, Employee, EmployeeElsewhere, Paged, TicketListItem, TransferEmployeeResult,
} from '../lib/types'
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
  const [traspasando, setTraspasando] = useState(false)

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

  // Dónde más del grupo existe esta persona. Se consulta aparte porque cruza empresas.
  const elsewhere = useQuery({
    queryKey: ['employee-elsewhere', id],
    queryFn: async () => (await api.get<EmployeeElsewhere[]>(`/employees/${id}/elsewhere`)).data,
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

          {/*
            Una persona no se muda de empresa: se liquida en una y entra en otra. El panel muestra
            dónde más está dentro del grupo y, desde aquí, se la lleva a otra empresa hermana sin
            volver a teclear su ficha.
          */}
          <Panel title="En el grupo">
            {elsewhere.isLoading ? (
              <Loading />
            ) : (elsewhere.data?.length ?? 0) === 0 ? (
              <p className="px-4 py-3 text-[13px]" style={{ color: 'var(--text-muted)' }}>
                Sólo está registrada en esta empresa.
              </p>
            ) : (
              <ul className="divide-y" style={{ borderColor: 'var(--line)' }}>
                {elsewhere.data!.map((otra) => (
                  <li key={otra.employeeId} className="px-4 py-2.5">
                    <div className="flex flex-wrap items-center gap-2">
                      <Tag>{otra.companyCode}</Tag>
                      <span className="text-[13px] font-semibold">{otra.companyName}</span>
                      <Badge tone={otra.status === 'Active' ? 'good' : 'neutral'}>
                        {employeeStatusLabel[otra.status]}
                      </Badge>
                    </div>
                    <p className="mt-0.5 text-[12px]" style={{ color: 'var(--text-muted)' }}>
                      {otra.position ?? 'Sin cargo'}
                      {otra.activeAssets > 0 && ` · ${otra.activeAssets} equipo(s) a su cargo allá`}
                    </p>
                  </li>
                ))}
              </ul>
            )}
            <div className="border-t px-4 py-3" style={{ borderColor: 'var(--line)' }}>
              <p className="text-[12px]" style={{ color: 'var(--text-muted)' }}>
                Cada empresa lleva su propia ficha, sus propias actas y su propio inventario. Para
                ver la de otra empresa hay que cambiarse a ella desde el selector de arriba.
              </p>
              {isCompanyAdmin && (
                <Button className="mt-3 w-full" onClick={() => setTraspasando(true)}>
                  <Building2 size={13} /> Llevar a otra empresa
                </Button>
              )}
            </div>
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

      {traspasando && (
        <TransferDialog
          person={person}
          activeAssets={active.length}
          onClose={() => setTraspasando(false)}
        />
      )}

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

/**
 * Lleva a la persona a otra empresa del grupo.
 *
 * No mueve nada: crea su ficha allá y, si se va, cierra la de aquí. Mover la ficha de empresa
 * dejaría sin nombre la cadena de custodia de los equipos que tuvo en ésta, y además no es lo que
 * pasa en la realidad —entre empresas hermanas uno se liquida en una y entra en la otra—.
 */
function TransferDialog({ person, activeAssets, onClose }: {
  person: Employee
  /** Equipos que tiene en esta empresa ahora mismo. */
  activeAssets: number
  onClose: () => void
}) {
  const queryClient = useQueryClient()
  const { session, activeCompany } = useAuth()
  const [targetCompanyId, setTargetCompanyId] = useState('')
  const [keepInCurrent, setKeepInCurrent] = useState(false)
  const [hireDate, setHireDate] = useState(new Date().toISOString().slice(0, 10))
  const [terminationDate, setTerminationDate] = useState(new Date().toISOString().slice(0, 10))
  const [error, setError] = useState<string | null>(null)
  const [done, setDone] = useState<TransferEmployeeResult | null>(null)

  // Sólo las empresas a las que entra el usuario, menos la actual.
  const destinos = (session?.companies ?? []).filter((c) => c.id !== activeCompany?.id)

  const transfer = useMutation({
    mutationFn: async () => {
      const { data } = await api.post<TransferEmployeeResult>(`/employees/${person.id}/transfer`, {
        targetCompanyId,
        keepInCurrentCompany: keepInCurrent,
        hireDate,
        terminationDate: keepInCurrent ? null : terminationDate,
      })
      return data
    },
    onSuccess: (data) => {
      setDone(data)
      queryClient.invalidateQueries({ queryKey: ['employee', person.id] })
      queryClient.invalidateQueries({ queryKey: ['employee-elsewhere', person.id] })
      queryClient.invalidateQueries({ queryKey: ['employees'] })
    },
    onError: (cause) => setError(errorMessage(cause, 'No se pudo llevar a la persona a la otra empresa.')),
  })

  // Irse con equipos en la mano dejaría al inventario sin custodio; la API también lo rechaza.
  const bloqueado = !keepInCurrent && activeAssets > 0

  return (
    <div className="fixed inset-0 z-50 flex items-start justify-center overflow-y-auto bg-black/50 p-4 py-10">
      <div className="panel w-full max-w-lg" style={{ background: 'var(--panel)' }}>
        <header className="border-b px-5 py-4" style={{ borderColor: 'var(--line)' }}>
          <h2 className="text-[17px] font-bold">Llevar a otra empresa</h2>
          <p className="text-[12px]" style={{ color: 'var(--text-muted)' }}>
            Se crea la ficha de <strong>{person.fullName}</strong> en la empresa que elija, copiando
            cédula, cargo, área y contacto. Su historial en {activeCompany?.name} se queda aquí,
            intacto.
          </p>
        </header>

        {done ? (
          <div className="space-y-4 px-5 py-5">
            <p className="text-[13px]">
              Listo. <strong>{person.fullName}</strong> ya está registrada en <strong>{done.companyName}</strong>
              {done.closedInOrigin
                ? `, y su ficha en ${activeCompany?.name} quedó inactiva con fecha de salida.`
                : ', y sigue activa también aquí.'}
            </p>
            <p className="text-[12px]" style={{ color: 'var(--text-muted)' }}>
              Para verla o entregarle equipos allá, cámbiese a {done.companyName} desde el selector
              de empresa, arriba a la izquierda.
            </p>
            <div className="flex justify-end">
              <Button variant="primary" onClick={onClose}>Entendido</Button>
            </div>
          </div>
        ) : (
          <form
            className="space-y-4 px-5 py-5"
            onSubmit={(e) => { e.preventDefault(); setError(null); transfer.mutate() }}
          >
            <Combobox
              label="Empresa de destino"
              required
              value={targetCompanyId}
              onChange={setTargetCompanyId}
              placeholder={destinos.length === 0 ? 'No hay otra empresa disponible' : 'Seleccione una empresa'}
              emptyMessage="No tiene acceso a otra empresa del grupo"
              options={destinos.map((c) => ({ value: c.id, label: c.name, hint: c.code }))}
            />

            <div className="space-y-2 rounded-sm border p-3" style={{ borderColor: 'var(--line)' }}>
              <label className="flex cursor-pointer items-start gap-2.5">
                <input
                  type="radio" className="mt-0.5" name="permanencia"
                  checked={!keepInCurrent}
                  onChange={() => setKeepInCurrent(false)}
                />
                <span>
                  <span className="block text-[13px] font-semibold">Se va a la otra empresa</span>
                  <span className="block text-[12px]" style={{ color: 'var(--text-muted)' }}>
                    Su ficha aquí queda inactiva con fecha de salida. Debe haber devuelto sus equipos.
                  </span>
                </span>
              </label>

              <label className="flex cursor-pointer items-start gap-2.5">
                <input
                  type="radio" className="mt-0.5" name="permanencia"
                  checked={keepInCurrent}
                  onChange={() => setKeepInCurrent(true)}
                />
                <span>
                  <span className="block text-[13px] font-semibold">Trabaja para las dos</span>
                  <span className="block text-[12px]" style={{ color: 'var(--text-muted)' }}>
                    Las dos fichas quedan activas y puede recibir equipos de cada empresa.
                  </span>
                </span>
              </label>
            </div>

            <div className="grid gap-4 sm:grid-cols-2">
              <Field label="Ingreso en destino" required>
                <Input type="date" value={hireDate} onChange={(e) => setHireDate(e.target.value)} required />
              </Field>
              {!keepInCurrent && (
                <Field label={`Salida de ${activeCompany?.code ?? 'esta empresa'}`} required>
                  <Input type="date" value={terminationDate} onChange={(e) => setTerminationDate(e.target.value)} required />
                </Field>
              )}
            </div>

            {bloqueado && (
              <ErrorNote
                message={`${person.fullName} todavía tiene ${activeAssets} equipo(s) en su poder aquí. ` +
                  'Registre el acta de devolución antes de darla por terminada, o elija «Trabaja para las dos».'}
              />
            )}

            {error && <ErrorNote message={error} />}

            <div className="flex justify-end gap-2">
              <Button type="button" onClick={onClose}>Cancelar</Button>
              <Button
                type="submit"
                variant="primary"
                disabled={!targetCompanyId || bloqueado}
                loading={transfer.isPending}
              >
                Llevar a la otra empresa
              </Button>
            </div>
          </form>
        )}
      </div>
    </div>
  )
}
