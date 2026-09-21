import { useEffect, useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Plus } from 'lucide-react'
import { api, errorMessage } from '../lib/api'
import type { Company, CompanyOverview, CompanyRole, Employee, MembershipInput, Paged, SequenceInfo, SlaPolicy, TicketCategory, UserAccount } from '../lib/types'
import { roleLabel, ticketPriorityLabel } from '../lib/format'
import { Badge, Button, ErrorNote, Field, Input, Loading, PageHeader, Panel, Textarea } from '../components/ui'
import { Combobox, optionsFrom } from '../components/Combobox'
import { TablePager } from '../components/TablePager'
import { SignatureManager } from '../components/SignaturePicker'
import { AssetCategoryManager } from '../components/AssetCategoryManager'
import { LocationManager } from '../components/LocationManager'
import { BackupManager } from '../components/BackupManager'
import { useAuth } from '../lib/auth'

type Tab = 'empresa' | 'acta' | 'firmas' | 'usuarios' | 'colas' | 'tipos' | 'ubicaciones' | 'empresas' | 'respaldos'

export default function SettingsPage() {
  const { session } = useAuth()
  const isSuperAdmin = Boolean(session?.user.isSuperAdmin)
  const [tab, setTab] = useState<Tab>('empresa')

  const tabs: { key: Tab; label: string }[] = [
    { key: 'empresa', label: 'Empresa' },
    { key: 'acta', label: 'Plantilla del acta' },
    { key: 'firmas', label: 'Firmas de TI' },
    { key: 'usuarios', label: 'Usuarios' },
    { key: 'colas', label: 'Colas y SLA' },
    { key: 'tipos', label: 'Tipos de equipo' },
    { key: 'ubicaciones', label: 'Ubicaciones' },
    // Sólo el superadministrador ve el grupo completo y puede dar de alta empresas nuevas.
    ...(isSuperAdmin
      ? [{ key: 'empresas' as Tab, label: 'Todas las empresas' },
         // El volcado abarca a todo el grupo, por eso vive con lo demás del superadministrador.
         { key: 'respaldos' as Tab, label: 'Respaldos' }]
      : []),
  ]

  return (
    <>
      <PageHeader
        eyebrow="Administración"
        title="Configuración"
        description="Datos de la empresa activa, el texto de sus actas, quién entra al sistema y con qué compromisos de atención."
      />

      <nav className="mb-4 flex flex-wrap gap-1 border-b" style={{ borderColor: 'var(--line)' }} role="tablist">
        {tabs.map((item) => (
          <button
            key={item.key}
            type="button"
            role="tab"
            aria-selected={tab === item.key}
            onClick={() => setTab(item.key)}
            className="px-3 py-2 text-[13px] font-semibold transition-colors"
            style={{
              color: tab === item.key ? 'var(--text)' : 'var(--text-muted)',
              boxShadow: tab === item.key ? 'inset 0 -2px 0 var(--brand)' : 'none',
            }}
          >
            {item.label}
          </button>
        ))}
      </nav>

      {tab === 'empresa' && <CompanySection scope="empresa" />}
      {tab === 'acta' && <CompanySection scope="acta" />}
      {tab === 'firmas' && <Panel title="Firmas guardadas del departamento de TI"><SignatureManager /></Panel>}
      {tab === 'usuarios' && <UsersSection isSuperAdmin={isSuperAdmin} />}
      {tab === 'colas' && <QueuesSection />}
      {tab === 'tipos' && <Panel title="Catálogo de tipos de equipo"><AssetCategoryManager /></Panel>}
      {tab === 'ubicaciones' && <Panel title="Ubicaciones de la oficina"><LocationManager /></Panel>}
      {tab === 'empresas' && <CompaniesSection />}
      {tab === 'respaldos' && <BackupManager />}
    </>
  )
}

function CompanySection({ scope }: { scope: 'empresa' | 'acta' }) {
  const queryClient = useQueryClient()
  const [form, setForm] = useState<Company | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [saved, setSaved] = useState(false)

  const company = useQuery({
    queryKey: ['company-current'],
    queryFn: async () => (await api.get<Company>('/companies/current')).data,
  })

  useEffect(() => { if (company.data) setForm(company.data) }, [company.data])

  const save = useMutation({
    mutationFn: async () => api.put('/companies/current', form),
    onSuccess: () => {
      setSaved(true)
      queryClient.invalidateQueries({ queryKey: ['company-current'] })
      setTimeout(() => setSaved(false), 2500)
    },
    onError: (cause) => setError(errorMessage(cause, 'No se pudieron guardar los cambios.')),
  })

  const uploadLogo = useMutation({
    mutationFn: async (file: File) => {
      const data = new FormData()
      data.append('file', file)
      return api.post('/companies/current/logo', data, { headers: { 'Content-Type': 'multipart/form-data' } })
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['company-current'] }),
    onError: (cause) => setError(errorMessage(cause, 'No se pudo subir el logo.')),
  })

  if (company.isLoading || !form) return <Loading />
  const update = (patch: Partial<Company>) => setForm({ ...form, ...patch })

  return (
    <form
      className="max-w-3xl"
      onSubmit={(e) => { e.preventDefault(); setError(null); save.mutate() }}
    >
      <Panel title={scope === 'empresa' ? 'Datos de la empresa' : 'Cómo se imprime el acta'}>
        <div className="grid gap-4 px-5 py-5 sm:grid-cols-2">
          {scope === 'empresa' ? (
            <>
              <Field label="Nombre" required><Input value={form.name} onChange={(e) => update({ name: e.target.value })} required /></Field>
              <Field label="Razón social"><Input value={form.legalName ?? ''} onChange={(e) => update({ legalName: e.target.value })} /></Field>
              <Field label="RUC"><Input value={form.taxId ?? ''} onChange={(e) => update({ taxId: e.target.value })} /></Field>
              <Field label="Ciudad" hint="Aparece en el encabezado del acta."><Input value={form.city} onChange={(e) => update({ city: e.target.value })} /></Field>
              <Field label="Dirección"><Input value={form.address ?? ''} onChange={(e) => update({ address: e.target.value })} /></Field>
              <Field label="Teléfono"><Input value={form.phone ?? ''} onChange={(e) => update({ phone: e.target.value })} /></Field>
              <Field label="Correo"><Input type="email" value={form.email ?? ''} onChange={(e) => update({ email: e.target.value })} /></Field>

              <Field label="Color de marca" hint="Tiñe el panel y el PDF del acta.">
                <div className="flex items-center gap-2">
                  <input
                    type="color"
                    value={form.primaryColor}
                    onChange={(e) => update({ primaryColor: e.target.value })}
                    className="h-9 w-12 rounded-sm border"
                    style={{ borderColor: 'var(--line)' }}
                    aria-label="Color de marca"
                  />
                  <Input value={form.primaryColor} onChange={(e) => update({ primaryColor: e.target.value })} />
                </div>
              </Field>

              <div className="sm:col-span-2">
                <Field label="Logo" hint="PNG o JPG, hasta 2 MB. Se imprime en la esquina del acta.">
                  <div className="flex items-center gap-3">
                    {form.logoPath && (
                      <img
                        src={`${import.meta.env.VITE_API_URL ?? '/api'}/companies/current/logo?companyId=${form.id}`}
                        alt=""
                        className="h-10 rounded-sm border"
                        style={{ borderColor: 'var(--line)' }}
                      />
                    )}
                    <Input
                      type="file"
                      accept=".png,.jpg,.jpeg"
                      onChange={(e) => {
                        const file = e.target.files?.[0]
                        if (file) uploadLogo.mutate(file)
                      }}
                    />
                  </div>
                </Field>
              </div>
            </>
          ) : (
            <>
              <div className="sm:col-span-2">
                <span className="eyebrow">Así se imprime el encabezado</span>
                <div className="mt-1.5 overflow-hidden rounded-sm border" style={{ borderColor: 'var(--line)' }}>
                  <HeaderPreview company={form} />
                </div>
              </div>

              <Combobox
                label="Encabezado del PDF"
                hint="Tomado del acta actual de cada empresa."
                value={form.actaHeaderStyle}
                onChange={(next) => update({ actaHeaderStyle: next as Company['actaHeaderStyle'] })}
                options={[
                  { value: 'Band', label: 'Banda de color a todo lo ancho', hint: 'Logo en blanco sobre el color de marca' },
                  { value: 'Plain', label: 'Sin banda', hint: 'Sólo el logo arriba a la izquierda' },
                ]}
              />

              <Field label="Color del título" hint="El del texto ACTA DE ENTREGA…; puede diferir del color de marca.">
                <div className="flex items-center gap-2">
                  <input
                    type="color"
                    value={form.titleColor}
                    onChange={(e) => update({ titleColor: e.target.value })}
                    className="h-9 w-12 rounded-sm border"
                    style={{ borderColor: 'var(--line)' }}
                    aria-label="Color del título del acta"
                  />
                  <Input value={form.titleColor} onChange={(e) => update({ titleColor: e.target.value })} />
                </div>
              </Field>

              <Field label="Departamento emisor" required hint="Se imprime como EMISOR en las entregas.">
                <Input value={form.itDepartmentName} onChange={(e) => update({ itDepartmentName: e.target.value })} required />
              </Field>
              <Field label="Prefijo de tickets"><Input value={form.ticketPrefix} onChange={(e) => update({ ticketPrefix: e.target.value })} /></Field>
              <Field label="Prefijo de actas de entrega" hint="Ejemplo: ACT-IC produce ACT-IC-000-001.">
                <Input value={form.actaDeliveryPrefix} onChange={(e) => update({ actaDeliveryPrefix: e.target.value })} />
              </Field>
              <Field label="Prefijo de actas de devolución">
                <Input value={form.actaReturnPrefix} onChange={(e) => update({ actaReturnPrefix: e.target.value })} />
              </Field>

              <div className="sm:col-span-2">
                <Field label="Título del acta de entrega">
                  <Input value={form.deliveryTitle} onChange={(e) => update({ deliveryTitle: e.target.value })} />
                </Field>
              </div>
              <div className="sm:col-span-2">
                <Field label="Declaración en la entrega">
                  <Textarea rows={4} value={form.deliveryDeclaration} onChange={(e) => update({ deliveryDeclaration: e.target.value })} />
                </Field>
              </div>

              <div className="sm:col-span-2">
                <Field label="Título del acta de devolución">
                  <Input value={form.returnTitle} onChange={(e) => update({ returnTitle: e.target.value })} />
                </Field>
              </div>
              <div className="sm:col-span-2">
                <Field label="Declaración en la devolución">
                  <Textarea rows={4} value={form.returnDeclaration} onChange={(e) => update({ returnDeclaration: e.target.value })} />
                </Field>
              </div>
            </>
          )}

          {error && <div className="sm:col-span-2"><ErrorNote message={error} /></div>}

          <div className="flex items-center justify-end gap-3 sm:col-span-2">
            {saved && <span className="text-[13px]" style={{ color: 'var(--color-ok)' }}>Cambios guardados</span>}
            <Button type="submit" variant="primary" loading={save.isPending}>Guardar cambios</Button>
          </div>
        </div>
      </Panel>

      {scope === 'acta' && <SequencesPanel />}
    </form>
  )
}

/**
 * Correlativos vigentes. Sirven para que el sistema continúe la numeración que la empresa ya
 * llevaba en papel, en vez de reiniciarla en uno.
 */
function SequencesPanel() {
  const queryClient = useQueryClient()
  const [drafts, setDrafts] = useState<Record<string, string>>({})
  const [error, setError] = useState<string | null>(null)
  const [savedScope, setSavedScope] = useState<string | null>(null)

  const sequences = useQuery({
    queryKey: ['sequences'],
    queryFn: async () => (await api.get<SequenceInfo[]>('/companies/current/sequences')).data,
  })

  const save = useMutation({
    mutationFn: async ({ scope, lastValue }: { scope: string; lastValue: number }) =>
      api.put(`/companies/current/sequences/${encodeURIComponent(scope)}`, { lastValue }),
    onSuccess: (_data, variables) => {
      setSavedScope(variables.scope)
      setDrafts((current) => {
        const next = { ...current }
        delete next[variables.scope]
        return next
      })
      queryClient.invalidateQueries({ queryKey: ['sequences'] })
      setTimeout(() => setSavedScope(null), 2500)
    },
    onError: (cause) => setError(errorMessage(cause, 'No se pudo cambiar el correlativo.')),
  })

  return (
    <Panel title="Numeración" className="mt-4">
      <div className="px-5 py-5">
        <p className="max-w-2xl text-[13px]" style={{ color: 'var(--text-muted)' }}>
          Si ya venían numerando actas en papel, ponga aquí el último número usado y el sistema
          seguirá desde el siguiente. No se puede bajar por debajo de un número ya emitido.
        </p>

        {sequences.isLoading ? <Loading /> : (
          <div className="mt-4 overflow-x-auto">
            <table className="grid-table">
              <thead>
                <tr><th>Documento</th><th>Último usado</th><th>Siguiente será</th><th /></tr>
              </thead>
              <tbody>
                {sequences.data?.map((sequence) => {
                  const draft = drafts[sequence.scope]
                  const dirty = draft !== undefined && Number(draft) !== sequence.lastValue
                  return (
                    <tr key={sequence.scope}>
                      <td className="font-semibold">{sequence.label}</td>
                      <td>
                        <Input
                          type="number"
                          min={sequence.highestUsed}
                          className="max-w-[120px]"
                          value={draft ?? String(sequence.lastValue)}
                          onChange={(e) => setDrafts({ ...drafts, [sequence.scope]: e.target.value })}
                          aria-label={`Último número usado de ${sequence.label}`}
                        />
                      </td>
                      <td className="font-mono text-[12px]">{sequence.nextNumber}</td>
                      <td className="text-right">
                        {savedScope === sequence.scope && (
                          <span className="mr-2 text-[12px]" style={{ color: 'var(--color-ok)' }}>Guardado</span>
                        )}
                        <Button
                          disabled={!dirty}
                          loading={save.isPending}
                          onClick={() => { setError(null); save.mutate({ scope: sequence.scope, lastValue: Number(draft) }) }}
                        >
                          Aplicar
                        </Button>
                      </td>
                    </tr>
                  )
                })}
              </tbody>
            </table>
          </div>
        )}

        {error && <div className="mt-3"><ErrorNote message={error} /></div>}
      </div>
    </Panel>
  )
}

function UsersSection({ isSuperAdmin }: { isSuperAdmin: boolean }) {
  const queryClient = useQueryClient()
  const [creating, setCreating] = useState(false)
  const [search, setSearch] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(25)
  const [form, setForm] = useState({ email: '', fullName: '', password: '', phone: '', role: 'Technician', employeeId: '' })
  const [error, setError] = useState<string | null>(null)

  // Una cuenta y una persona son cosas distintas: la cuenta inicia sesión, la persona recibe
  // equipos y firma actas. Vincularlas hace que su portal muestre sus propios equipos y tickets.
  const personas = useQuery({
    queryKey: ['employees-sin-cuenta'],
    queryFn: async () =>
      (await api.get<Paged<Employee>>('/employees', { params: { pageSize: 200 } })).data.items
        .filter((e) => !e.userId),
  })

  const [editing, setEditing] = useState<UserAccount | null>(null)

  // El superadmin ve a todos los usuarios del grupo; un admin de empresa sólo a los suyos.
  const users = useQuery({
    queryKey: ['users', isSuperAdmin, search, page, pageSize],
    queryFn: async () =>
      (await api.get<Paged<UserAccount>>(isSuperAdmin ? '/users/all' : '/users', {
        params: { search: search || undefined, page, pageSize },
      })).data,
  })

  const create = useMutation({
    mutationFn: async () => api.post('/users', { ...form, employeeId: form.employeeId || null }),
    onSuccess: () => {
      setCreating(false)
      setForm({ email: '', fullName: '', password: '', phone: '', role: 'Technician', employeeId: '' })
      queryClient.invalidateQueries({ queryKey: ['users'] })
      queryClient.invalidateQueries({ queryKey: ['employees'] })
    },
    onError: (cause) => setError(errorMessage(cause, 'No se pudo crear el usuario.')),
  })

  return (
    <div className="max-w-4xl space-y-4">
      <Panel
        title="Usuarios con acceso"
        action={
          <div className="flex items-center gap-2">
            <Input
              placeholder="Nombre o correo"
              value={search}
              onChange={(e) => { setSearch(e.target.value); setPage(1) }}
              aria-label="Buscar usuarios"
              className="w-[200px]"
            />
            <Button variant="primary" onClick={() => setCreating((open) => !open)}><Plus size={14} /> Agregar usuario</Button>
          </div>
        }
      >
        {creating && (
          <form
            className="grid gap-4 border-b px-5 py-5 sm:grid-cols-2"
            style={{ borderColor: 'var(--line)' }}
            onSubmit={(e) => { e.preventDefault(); setError(null); create.mutate() }}
          >
            <div className="sm:col-span-2">
              <Combobox
                label="Persona a la que corresponde"
                hint="Vincúlela si esta persona también recibe equipos: su portal mostrará lo suyo y sus actas quedarán ligadas a la misma ficha."
                value={form.employeeId}
                onChange={(next) => {
                  const persona = personas.data?.find((p) => p.id === next)
                  // Se copian nombre y correo de la ficha para no retipearlos ni discrepar.
                  setForm({
                    ...form,
                    employeeId: next,
                    fullName: persona?.fullName ?? form.fullName,
                    email: persona?.email ?? form.email,
                  })
                }}
                searchPlaceholder="Nombre, cargo o área…"
                options={[
                  { value: '', label: 'Ninguna — sólo cuenta de acceso' },
                  ...(personas.data ?? []).map((p) => ({
                    value: p.id,
                    label: p.fullName,
                    hint: [p.position, p.department].filter(Boolean).join(' · ') || undefined,
                  })),
                ]}
              />
            </div>

            <Field label="Nombre completo" required><Input value={form.fullName} onChange={(e) => setForm({ ...form, fullName: e.target.value })} required /></Field>
            <Field label="Correo" required><Input type="email" value={form.email} onChange={(e) => setForm({ ...form, email: e.target.value })} required /></Field>
            <Field label="Contraseña temporal" required hint="Mínimo 10 caracteres. Se le pedirá cambiarla al entrar.">
              <Input type="text" value={form.password} onChange={(e) => setForm({ ...form, password: e.target.value })} required minLength={10} />
            </Field>
            <Combobox
              label="Rol"
              hint="Empleado sólo ve el portal; técnico gestiona equipos y tickets."
              value={form.role}
              onChange={(next) => setForm({ ...form, role: next })}
              options={optionsFrom(roleLabel)}
            />

            {error && <div className="sm:col-span-2"><ErrorNote message={error} /></div>}

            <div className="flex justify-end gap-2 sm:col-span-2">
              <Button type="button" onClick={() => setCreating(false)}>Cancelar</Button>
              <Button type="submit" variant="primary" loading={create.isPending}>Crear usuario</Button>
            </div>
          </form>
        )}

        {users.isLoading ? <Loading /> : (
          <div className="overflow-x-auto">
            <table className="grid-table">
              <thead>
                <tr><th>Nombre</th><th>Correo</th><th>Empresas y rol</th><th>Estado</th>{isSuperAdmin && <th />}</tr>
              </thead>
              <tbody>
                {users.data?.items.map((user) => (
                  <tr key={user.id}>
                    <td>
                      <span className="flex items-center gap-2 font-semibold">
                        {user.fullName}
                        {user.isSuperAdmin && <Badge tone="brand">Superadmin</Badge>}
                      </span>
                    </td>
                    <td>{user.email}</td>
                    <td>
                      {user.companies.length === 0
                        ? <span style={{ color: 'var(--text-muted)' }}>Sin acceso a ninguna empresa</span>
                        : (
                          <span className="flex flex-wrap gap-1.5">
                            {user.companies.map((c) => (
                              <Badge key={c.companyId}>{c.companyName} · {roleLabel[c.role]}</Badge>
                            ))}
                          </span>
                        )}
                    </td>
                    <td><Badge tone={user.isActive ? 'good' : 'neutral'}>{user.isActive ? 'Activo' : 'Inactivo'}</Badge></td>
                    {isSuperAdmin && (
                      <td className="text-right">
                        <Button onClick={() => setEditing(user)}>Accesos</Button>
                      </td>
                    )}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Panel>

      {users.data && (
        <TablePager
          total={users.data.total}
          page={users.data.page}
          pageSize={pageSize}
          onPageChange={setPage}
          onPageSizeChange={(size) => { setPageSize(size); setPage(1) }}
          noun="usuarios"
        />
      )}

      {editing && <MembershipDialog user={editing} onClose={() => setEditing(null)} />}
    </div>
  )
}

/** Define a qué empresas entra un usuario y con qué rol en cada una. */
function MembershipDialog({ user, onClose }: { user: UserAccount; onClose: () => void }) {
  const queryClient = useQueryClient()
  const [memberships, setMemberships] = useState<MembershipInput[]>(
    user.companies.map((c) => ({ companyId: c.companyId, role: c.role, isDefault: c.isDefault })),
  )
  const [error, setError] = useState<string | null>(null)

  const companies = useQuery({
    queryKey: ['companies-all'],
    queryFn: async () => (await api.get<CompanyOverview[]>('/companies/all')).data,
  })

  const save = useMutation({
    mutationFn: async () => api.put(`/users/${user.id}/memberships`, { memberships }),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['users'] })
      onClose()
    },
    onError: (cause) => setError(errorMessage(cause, 'No se pudieron guardar los accesos.')),
  })

  function toggle(companyId: string, checked: boolean) {
    setMemberships((current) => checked
      ? [...current, { companyId, role: 'Technician', isDefault: current.length === 0 }]
      : current.filter((m) => m.companyId !== companyId))
  }

  return (
    <div className="fixed inset-0 z-50 flex items-start justify-center overflow-y-auto bg-black/50 p-4 py-10">
      <div className="panel w-full max-w-xl">
        <header className="border-b px-5 py-4" style={{ borderColor: 'var(--line)' }}>
          <h2 className="text-[17px] font-bold">Accesos de {user.fullName}</h2>
          <p className="text-[12px]" style={{ color: 'var(--text-muted)' }}>
            Quitar una empresa cierra sus sesiones abiertas, para que un token vigente no siga dando acceso.
          </p>
        </header>

        <form className="px-5 py-5" onSubmit={(e) => { e.preventDefault(); setError(null); save.mutate() }}>
          {companies.isLoading ? <Loading /> : (
            <ul className="space-y-2">
              {companies.data?.map((company) => {
                const membership = memberships.find((m) => m.companyId === company.id)
                return (
                  <li key={company.id} className="rounded-sm border px-3 py-2.5" style={{ borderColor: 'var(--line)' }}>
                    <label className="flex cursor-pointer items-center gap-3">
                      <input
                        type="checkbox"
                        checked={Boolean(membership)}
                        onChange={(e) => toggle(company.id, e.target.checked)}
                      />
                      <span className="h-3 w-3 rounded-full" style={{ background: company.primaryColor }} />
                      <span className="flex-1 text-[13px] font-semibold">{company.name}</span>
                    </label>

                    {membership && (
                      <div className="mt-2 pl-7">
                        <Combobox
                          srLabel={`Rol en ${company.name}`}
                          value={membership.role}
                          onChange={(next) => setMemberships((current) => current.map((m) =>
                            m.companyId === company.id ? { ...m, role: next as CompanyRole } : m))}
                          options={optionsFrom(roleLabel)}
                        />
                      </div>
                    )}
                  </li>
                )
              })}
            </ul>
          )}

          {error && <div className="mt-3"><ErrorNote message={error} /></div>}

          <div className="mt-4 flex justify-end gap-2">
            <Button type="button" onClick={onClose}>Cancelar</Button>
            <Button type="submit" variant="primary" loading={save.isPending}>Guardar accesos</Button>
          </div>
        </form>
      </div>
    </div>
  )
}

function QueuesSection() {
  const categories = useQuery({
    queryKey: ['ticket-categories'],
    queryFn: async () => (await api.get<TicketCategory[]>('/ticket-categories')).data,
  })

  const policies = useQuery({
    queryKey: ['sla-policies'],
    queryFn: async () => (await api.get<SlaPolicy[]>('/sla-policies')).data,
  })

  return (
    <div className="max-w-4xl space-y-4">
      <Panel title="Categorías de ticket">
        {categories.isLoading ? <Loading /> : (
          <div className="overflow-x-auto">
            <table className="grid-table">
              <thead><tr><th>Categoría</th><th>Prioridad por defecto</th><th>Estado</th></tr></thead>
              <tbody>
                {categories.data?.map((category) => (
                  <tr key={category.id}>
                    <td className="flex items-center gap-2">
                      {category.color && <span className="h-2.5 w-2.5 rounded-full" style={{ background: category.color }} />}
                      <span className="font-semibold">{category.name}</span>
                    </td>
                    <td>{ticketPriorityLabel[category.defaultPriority]}</td>
                    <td><Badge tone={category.isActive ? 'good' : 'neutral'}>{category.isActive ? 'Activa' : 'Inactiva'}</Badge></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Panel>

      <Panel title="Compromisos de atención (SLA)">
        {policies.isLoading ? <Loading /> : (
          <div className="overflow-x-auto">
            <table className="grid-table">
              <thead>
                <tr><th>Política</th><th>Prioridad</th><th>Primera respuesta</th><th>Resolución</th><th>Horario</th></tr>
              </thead>
              <tbody>
                {policies.data?.map((policy) => (
                  <tr key={policy.id}>
                    <td className="font-semibold">{policy.name}{policy.isDefault && <Badge tone="brand">Por defecto</Badge>}</td>
                    <td>{ticketPriorityLabel[policy.priority]}</td>
                    <td>{formatMinutes(policy.firstResponseMinutes)}</td>
                    <td>{formatMinutes(policy.resolutionMinutes)}</td>
                    <td>{policy.businessHoursOnly ? `${policy.businessStart.slice(0, 5)}–${policy.businessEnd.slice(0, 5)} L-V` : 'Continuo 24/7'}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Panel>
    </div>
  )
}

function formatMinutes(minutes: number) {
  if (minutes < 60) return `${minutes} min`
  if (minutes < 1440) return `${Math.round(minutes / 60)} h`
  return `${Math.round(minutes / 1440)} días`
}

/**
 * Reproduce en pantalla la primera pulgada del PDF, para que el color y el estilo del
 * encabezado se puedan elegir viéndolos y no imaginándolos.
 */
function HeaderPreview({ company }: { company: Company }) {
  const logoUrl = company.logoPath
    ? `${import.meta.env.VITE_API_URL ?? '/api'}/companies/current/logo?companyId=${company.id}`
    : null
  const onBrand = readableOn(company.primaryColor)

  return (
    <div style={{ background: '#fff' }}>
      {company.actaHeaderStyle === 'Band' ? (
        <div className="flex items-center justify-between px-5 py-4" style={{ background: company.primaryColor }}>
          {logoUrl
            ? <img src={logoUrl} alt="" className="h-6" />
            : <span className="font-display text-[15px] font-bold" style={{ color: onBrand }}>{company.name.toUpperCase()}</span>}
          <span className="text-[11px] font-bold" style={{ color: onBrand }}>
            N.º: {company.actaDeliveryPrefix}-000-001
          </span>
        </div>
      ) : (
        <div className="flex items-start justify-between px-5 pb-2 pt-5">
          {logoUrl
            ? <img src={logoUrl} alt="" className="h-10" />
            : <span className="font-display text-[15px] font-bold">{company.name.toUpperCase()}</span>}
          <span className="text-[11px] font-bold" style={{ color: '#111' }}>
            N.º: {company.actaDeliveryPrefix}-000-001
          </span>
        </div>
      )}

      <p className="px-5 py-4 text-center font-display text-[13px] font-bold" style={{ color: company.titleColor }}>
        {company.deliveryTitle}
      </p>

      <div className="flex px-5 pb-5">
        {['EMISOR', 'RECEPTOR', 'TIPO', 'SERIE'].map((head) => (
          <span
            key={head}
            className="flex-1 px-2 py-1 text-[9px] font-bold"
            style={{ background: company.primaryColor, color: onBrand }}
          >
            {head}
          </span>
        ))}
      </div>
    </div>
  )
}

/** Blanco o casi negro según cuál contraste mejor; misma regla que usa el generador del PDF. */
function readableOn(hex: string) {
  const value = hex.replace('#', '')
  if (value.length !== 6) return '#fff'
  const [r, g, b] = [0, 2, 4].map((i) => parseInt(value.slice(i, i + 2), 16))
  return (0.299 * r + 0.587 * g + 0.114 * b) / 255 > 0.6 ? '#14181F' : '#FFFFFF'
}

/** Vista del superadministrador: todas las empresas del grupo y alta de una nueva. */
function CompaniesSection() {
  const queryClient = useQueryClient()
  const { switchCompany } = useAuth()
  const [creating, setCreating] = useState(false)

  const companies = useQuery({
    queryKey: ['companies-all'],
    queryFn: async () => (await api.get<CompanyOverview[]>('/companies/all')).data,
  })

  async function open(companyId: string) {
    await switchCompany(companyId)
    location.assign('/configuracion')
  }

  return (
    <div className="max-w-4xl space-y-4">
      <Panel
        title="Empresas del grupo"
        action={<Button variant="primary" onClick={() => setCreating(true)}><Plus size={14} /> Nueva empresa</Button>}
      >
        {companies.isLoading ? <Loading /> : (
          <div className="overflow-x-auto">
            <table className="grid-table">
              <thead>
                <tr>
                  <th>Empresa</th><th className="text-right">Usuarios</th><th className="text-right">Personas</th>
                  <th className="text-right">Equipos</th><th className="text-right">Tickets</th>
                  <th className="text-right">Actas</th><th>Estado</th><th />
                </tr>
              </thead>
              <tbody>
                {companies.data?.map((company) => (
                  <tr key={company.id}>
                    <td>
                      <span className="flex items-center gap-2">
                        <span
                          className="grid h-7 w-7 place-items-center rounded-sm font-mono text-[11px] font-bold text-white"
                          style={{ background: company.primaryColor }}
                        >
                          {company.code}
                        </span>
                        <span className="font-semibold">{company.name}</span>
                      </span>
                    </td>
                    <td className="text-right tabular-nums">{company.users}</td>
                    <td className="text-right tabular-nums">{company.employees}</td>
                    <td className="text-right tabular-nums">{company.assets}</td>
                    <td className="text-right tabular-nums">{company.tickets}</td>
                    <td className="text-right tabular-nums">{company.actas}</td>
                    <td><Badge tone={company.isActive ? 'good' : 'neutral'}>{company.isActive ? 'Activa' : 'Inactiva'}</Badge></td>
                    <td className="text-right"><Button onClick={() => open(company.id)}>Abrir</Button></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Panel>

      {creating && (
        <NewCompanyDialog
          onClose={() => setCreating(false)}
          onCreated={() => {
            queryClient.invalidateQueries({ queryKey: ['companies-all'] })
            setCreating(false)
          }}
        />
      )}
    </div>
  )
}

function NewCompanyDialog({ onClose, onCreated }: { onClose: () => void; onCreated: () => void }) {
  const [form, setForm] = useState({
    code: '', name: '', legalName: '', taxId: '', city: 'Guayaquil',
    primaryColor: '#1F497D', titleColor: '#1F497D', actaHeaderStyle: 'Band' as Company['actaHeaderStyle'],
    itDepartmentName: '',
  })
  const [error, setError] = useState<string | null>(null)

  const create = useMutation({
    mutationFn: async () => {
      return api.post('/companies', {
        // Vacío = el servidor lo deriva del nombre, igual que el resto de códigos internos.
        code: form.code.trim().toUpperCase() || null,
        name: form.name.trim(),
        legalName: form.legalName || null,
        taxId: form.taxId || null,
        city: form.city,
        address: null, phone: null, email: null,
        primaryColor: form.primaryColor,
        titleColor: form.titleColor,
        actaHeaderStyle: form.actaHeaderStyle,
        itDepartmentName: form.itDepartmentName.trim() || null,
        // Los prefijos los arma el servidor con el código definitivo: ACT-XX, DEV-XX, TK-XX.
        actaDeliveryPrefix: null,
        actaReturnPrefix: null,
        ticketPrefix: null,
        deliveryTitle: 'ACTA DE ENTREGA Y RECEPCIÓN DE EQUIPOS INFORMÁTICOS',
        returnTitle: 'ACTA DE DEVOLUCIÓN Y RECEPCIÓN DE EQUIPOS INFORMÁTICOS',
        deliveryDeclaration: 'El receptor manifiesta haber recibido los equipos informáticos anteriormente descritos en las condiciones indicadas y se compromete a su correcta custodia y utilización conforme a las políticas y procedimientos establecidos por la organización.',
        returnDeclaration: 'El emisor hace entrega de los equipos informáticos anteriormente descritos, en el estado indicado, y el Departamento de IT los recibe verificando su estado y funcionamiento. Las partes dejan constancia de la devolución conforme a las políticas y procedimientos establecidos por la organización.',
        isActive: true,
      })
    },
    onSuccess: onCreated,
    onError: (cause) => setError(errorMessage(cause, 'No se pudo crear la empresa.')),
  })

  return (
    <div className="fixed inset-0 z-50 flex items-start justify-center overflow-y-auto bg-black/50 p-4 py-10">
      <div className="panel w-full max-w-xl">
        <header className="border-b px-5 py-4" style={{ borderColor: 'var(--line)' }}>
          <h2 className="text-[17px] font-bold">Nueva empresa</h2>
          <p className="text-[12px]" style={{ color: 'var(--text-muted)' }}>
            Nace con sus colas de soporte y políticas de SLA, y usted queda como administrador.
            El texto de las actas se ajusta después en Plantilla del acta.
          </p>
        </header>

        <form className="grid gap-4 px-5 py-5 sm:grid-cols-2" onSubmit={(e) => { e.preventDefault(); setError(null); create.mutate() }}>
          <Field label="Nombre" required>
            <Input value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} required placeholder="TRANSCARGO" autoFocus />
          </Field>
          <Field
            label="Código"
            hint="Opcional: si lo deja vacío sale del nombre. Queda impreso en cada acta (ACT-XX-000-001) y no cambia después."
          >
            <Input
              value={form.code}
              onChange={(e) => setForm({ ...form, code: e.target.value.toUpperCase() })}
              minLength={2} maxLength={6} placeholder="TX"
            />
          </Field>
          <Field label="Razón social"><Input value={form.legalName} onChange={(e) => setForm({ ...form, legalName: e.target.value })} /></Field>
          <Field label="RUC"><Input value={form.taxId} onChange={(e) => setForm({ ...form, taxId: e.target.value })} /></Field>
          <Field label="Ciudad"><Input value={form.city} onChange={(e) => setForm({ ...form, city: e.target.value })} /></Field>
          <Field label="Departamento emisor" hint="Si lo deja vacío se arma con el nombre.">
            <Input value={form.itDepartmentName} onChange={(e) => setForm({ ...form, itDepartmentName: e.target.value })} placeholder="DEPARTAMENTO IT TRANSCARGO" />
          </Field>

          <Field label="Color de marca">
            <div className="flex items-center gap-2">
              <input
                type="color" value={form.primaryColor}
                onChange={(e) => setForm({ ...form, primaryColor: e.target.value, titleColor: e.target.value })}
                className="h-9 w-12 rounded-sm border" style={{ borderColor: 'var(--line)' }}
                aria-label="Color de marca"
              />
              <Input value={form.primaryColor} onChange={(e) => setForm({ ...form, primaryColor: e.target.value })} />
            </div>
          </Field>

          <Combobox
            label="Encabezado del acta"
            value={form.actaHeaderStyle}
            onChange={(next) => setForm({ ...form, actaHeaderStyle: next as Company['actaHeaderStyle'] })}
            options={[
              { value: 'Band', label: 'Banda de color a todo lo ancho' },
              { value: 'Plain', label: 'Sin banda' },
            ]}
          />

          {error && <div className="sm:col-span-2"><ErrorNote message={error} /></div>}

          <div className="flex justify-end gap-2 sm:col-span-2">
            <Button type="button" onClick={onClose}>Cancelar</Button>
            <Button type="submit" variant="primary" loading={create.isPending}>Crear empresa</Button>
          </div>
        </form>
      </div>
    </div>
  )
}
