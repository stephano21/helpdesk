import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Copy, Plus, Trash2 } from 'lucide-react'
import { api, errorMessage } from '../lib/api'
import type { ApiKey, ChatIntegration, InboundEmailAccount, TicketCategory, Webhook } from '../lib/types'
import { formatDateTime } from '../lib/format'
import { Badge, Button, EmptyState, ErrorNote, Field, Input, Loading, PageHeader, Panel } from '../components/ui'
import { Combobox } from '../components/Combobox'

type Tab = 'api' | 'webhooks' | 'correo' | 'chat'

const tabs: { key: Tab; label: string; blurb: string }[] = [
  { key: 'api', label: 'API pública', blurb: 'Claves para que otros sistemas creen y consulten tickets.' },
  { key: 'webhooks', label: 'Webhooks', blurb: 'Avisos salientes cuando algo cambia en un ticket, equipo o acta.' },
  { key: 'correo', label: 'Correo', blurb: 'Buzón vigilado: cada correo entrante se vuelve ticket.' },
  { key: 'chat', label: 'WhatsApp y Telegram', blurb: 'Tickets abiertos desde una conversación de chat.' },
]

export default function IntegrationsPage() {
  const [tab, setTab] = useState<Tab>('api')
  const current = tabs.find((item) => item.key === tab)!

  return (
    <>
      <PageHeader
        eyebrow="Automatización"
        title="Integraciones"
        description="Formas de que los tickets se creen solos, sin que nadie tenga que abrir este panel."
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

      <p className="mb-4 max-w-2xl text-[13px]" style={{ color: 'var(--text-muted)' }}>{current.blurb}</p>

      {tab === 'api' && <ApiKeysSection />}
      {tab === 'webhooks' && <WebhooksSection />}
      {tab === 'correo' && <InboundEmailSection />}
      {tab === 'chat' && <ChatSection />}
    </>
  )
}

function CopyField({ label, value }: { label: string; value: string }) {
  const [copied, setCopied] = useState(false)

  return (
    <div>
      <span className="eyebrow">{label}</span>
      <div className="mt-1.5 flex gap-2">
        <Input readOnly value={value} className="font-mono text-[12px]" onFocus={(e) => e.currentTarget.select()} />
        <Button
          type="button"
          onClick={async () => {
            await navigator.clipboard.writeText(value)
            setCopied(true)
            setTimeout(() => setCopied(false), 2000)
          }}
        >
          <Copy size={14} /> {copied ? 'Copiado' : 'Copiar'}
        </Button>
      </div>
    </div>
  )
}

function ApiKeysSection() {
  const queryClient = useQueryClient()
  const [name, setName] = useState('')
  const [scopes, setScopes] = useState('tickets:write,tickets:read')
  const [issued, setIssued] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)

  const keys = useQuery({
    queryKey: ['api-keys'],
    queryFn: async () => (await api.get<ApiKey[]>('/integrations/api-keys')).data,
  })

  const create = useMutation({
    mutationFn: async () => (await api.post<{ plainTextKey: string }>('/integrations/api-keys', { name, scopes })).data,
    onSuccess: (data) => {
      setIssued(data.plainTextKey)
      setName('')
      queryClient.invalidateQueries({ queryKey: ['api-keys'] })
    },
    onError: (cause) => setError(errorMessage(cause, 'No se pudo crear la clave.')),
  })

  const revoke = useMutation({
    mutationFn: async (id: string) => api.delete(`/integrations/api-keys/${id}`),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['api-keys'] }),
  })

  return (
    <div className="max-w-3xl space-y-4">
      {issued && (
        <Panel title="Guarde esta clave ahora">
          <div className="space-y-3 px-5 py-5">
            <p className="text-[13px]" style={{ color: 'var(--text-muted)' }}>
              Es la única vez que se muestra completa. Después sólo quedará el prefijo para identificarla.
            </p>
            <CopyField label="Clave" value={issued} />
            <Button onClick={() => setIssued(null)}>Ya la guardé</Button>
          </div>
        </Panel>
      )}

      <Panel title="Crear clave">
        <form
          className="grid gap-4 px-5 py-5 sm:grid-cols-[1fr_220px_auto] sm:items-end"
          onSubmit={(e) => { e.preventDefault(); setError(null); create.mutate() }}
        >
          <Field label="Para qué sistema" required>
            <Input value={name} onChange={(e) => setName(e.target.value)} required placeholder="Monitoreo Zabbix" />
          </Field>
          <Combobox
            label="Permisos"
            value={scopes}
            onChange={setScopes}
            options={[
              { value: 'tickets:write,tickets:read', label: 'Crear y leer tickets' },
              { value: 'tickets:read', label: 'Sólo leer tickets' },
              { value: 'tickets:write,tickets:read,assets:read', label: 'Tickets y leer inventario' },
            ]}
          />
          <Button type="submit" variant="primary" loading={create.isPending}><Plus size={14} /> Crear</Button>
          {error && <div className="sm:col-span-3"><ErrorNote message={error} /></div>}
        </form>
      </Panel>

      <Panel title="Claves activas">
        {keys.isLoading ? <Loading /> : (keys.data?.length ?? 0) === 0 ? (
          <EmptyState title="Sin claves" description="Cree una para que un sistema externo abra tickets por la API." />
        ) : (
          <div className="overflow-x-auto">
            <table className="grid-table">
              <thead><tr><th>Sistema</th><th>Clave</th><th>Permisos</th><th>Último uso</th><th>Estado</th><th /></tr></thead>
              <tbody>
                {keys.data!.map((key) => (
                  <tr key={key.id}>
                    <td className="font-semibold">{key.name}</td>
                    <td className="font-mono text-[12px]">{key.prefix}…</td>
                    <td className="text-[12px]">{key.scopes}</td>
                    <td>{key.lastUsedAt ? formatDateTime(key.lastUsedAt) : 'Nunca'}</td>
                    <td><Badge tone={key.isActive ? 'good' : 'neutral'}>{key.isActive ? 'Activa' : 'Revocada'}</Badge></td>
                    <td className="text-right">
                      {key.isActive && (
                        <Button variant="danger" onClick={() => revoke.mutate(key.id)}><Trash2 size={13} /> Revocar</Button>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Panel>

      <Panel title="Cómo se usa">
        <pre
          className="overflow-x-auto px-5 py-4 font-mono text-[12px] leading-relaxed"
          style={{ color: 'var(--text-muted)' }}
        >{`curl -X POST ${location.origin}/api/public/v1/tickets \\
  -H "X-Api-Key: hd_xxxxxxxx" \\
  -H "Content-Type: application/json" \\
  -d '{
    "subject": "Servidor de facturación sin respuesta",
    "description": "El monitoreo detectó 3 fallos seguidos.",
    "priority": "Critical",
    "category": "Redes y conectividad",
    "requesterEmail": "monitoreo@empresa.com",
    "assetTag": "IC-PC-0003",
    "externalRef": "zabbix-evt-99182"
  }'`}</pre>
        <p className="border-t px-5 py-3 text-[12px]" style={{ borderColor: 'var(--line)', color: 'var(--text-muted)' }}>
          <code>externalRef</code> evita duplicados: si el mismo sistema reintenta, se devuelve el ticket ya creado.
        </p>
      </Panel>
    </div>
  )
}

const webhookEvents = [
  'TicketCreated', 'TicketUpdated', 'TicketStatusChanged', 'TicketCommented',
  'TicketResolved', 'TicketClosed', 'TicketSlaBreached',
  'AssetAssigned', 'AssetReturned', 'ActaIssued', 'ActaSigned',
]

function WebhooksSection() {
  const queryClient = useQueryClient()
  const [form, setForm] = useState({ name: '', url: '', events: ['TicketCreated', 'TicketStatusChanged'] })
  const [secret, setSecret] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)

  const webhooks = useQuery({
    queryKey: ['webhooks'],
    queryFn: async () => (await api.get<Webhook[]>('/integrations/webhooks')).data,
  })

  const create = useMutation({
    mutationFn: async () => (await api.post<{ secret: string }>('/integrations/webhooks', form)).data,
    onSuccess: (data) => {
      setSecret(data.secret)
      setForm({ name: '', url: '', events: ['TicketCreated'] })
      queryClient.invalidateQueries({ queryKey: ['webhooks'] })
    },
    onError: (cause) => setError(errorMessage(cause, 'No se pudo crear el webhook.')),
  })

  const remove = useMutation({
    mutationFn: async (id: string) => api.delete(`/integrations/webhooks/${id}`),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['webhooks'] }),
  })

  return (
    <div className="max-w-3xl space-y-4">
      {secret && (
        <Panel title="Secreto de firma">
          <div className="space-y-3 px-5 py-5">
            <p className="text-[13px]" style={{ color: 'var(--text-muted)' }}>
              Cada envío lleva la cabecera <code>X-Helpdesk-Signature</code> con un HMAC-SHA256 del cuerpo usando este secreto.
              Valídelo en su servicio para confirmar que el aviso vino de aquí.
            </p>
            <CopyField label="Secreto" value={secret} />
            <Button onClick={() => setSecret(null)}>Ya lo guardé</Button>
          </div>
        </Panel>
      )}

      <Panel title="Nuevo webhook">
        <form className="grid gap-4 px-5 py-5" onSubmit={(e) => { e.preventDefault(); setError(null); create.mutate() }}>
          <div className="grid gap-4 sm:grid-cols-2">
            <Field label="Nombre" required><Input value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} required placeholder="Canal de Slack de soporte" /></Field>
            <Field label="URL (HTTPS)" required><Input type="url" value={form.url} onChange={(e) => setForm({ ...form, url: e.target.value })} required placeholder="https://hooks.ejemplo.com/soporte" /></Field>
          </div>

          <fieldset>
            <legend className="eyebrow">Eventos</legend>
            <div className="mt-2 flex flex-wrap gap-x-4 gap-y-2">
              {webhookEvents.map((event) => (
                <label key={event} className="flex items-center gap-2 text-[13px]">
                  <input
                    type="checkbox"
                    checked={form.events.includes(event)}
                    onChange={(e) => setForm({
                      ...form,
                      events: e.target.checked ? [...form.events, event] : form.events.filter((value) => value !== event),
                    })}
                  />
                  {event}
                </label>
              ))}
            </div>
          </fieldset>

          {error && <ErrorNote message={error} />}

          <div className="flex justify-end">
            <Button type="submit" variant="primary" loading={create.isPending} disabled={form.events.length === 0}>
              <Plus size={14} /> Crear webhook
            </Button>
          </div>
        </form>
      </Panel>

      <Panel title="Webhooks configurados">
        {webhooks.isLoading ? <Loading /> : (webhooks.data?.length ?? 0) === 0 ? (
          <EmptyState title="Sin webhooks" description="Agregue uno para avisar a Slack, Teams o su propio sistema." />
        ) : (
          <ul className="divide-y" style={{ borderColor: 'var(--line)' }}>
            {webhooks.data!.map((webhook) => (
              <li key={webhook.id} className="px-5 py-4">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <span className="text-[14px] font-bold">{webhook.name}</span>
                  <div className="flex items-center gap-2">
                    <Badge tone={webhook.isActive ? 'good' : 'neutral'}>{webhook.isActive ? 'Activo' : 'Inactivo'}</Badge>
                    <Button variant="danger" onClick={() => remove.mutate(webhook.id)}><Trash2 size={13} /> Eliminar</Button>
                  </div>
                </div>
                <p className="mt-1 break-all font-mono text-[12px]" style={{ color: 'var(--text-muted)' }}>{webhook.url}</p>
                <p className="mt-1 text-[12px]" style={{ color: 'var(--text-muted)' }}>{webhook.events.split(',').join(' · ')}</p>
                {webhook.lastError && <p className="mt-1 text-[12px]" style={{ color: 'var(--color-alert)' }}>Último error: {webhook.lastError}</p>}
                {webhook.lastSuccessAt && <p className="mt-1 text-[12px]" style={{ color: 'var(--text-muted)' }}>Última entrega correcta: {formatDateTime(webhook.lastSuccessAt)}</p>}
              </li>
            ))}
          </ul>
        )}
      </Panel>
    </div>
  )
}

function InboundEmailSection() {
  const queryClient = useQueryClient()
  const [form, setForm] = useState({
    name: '', emailAddress: '', host: '', port: 993, useSsl: true,
    username: '', password: '', folder: 'INBOX', pollIntervalSeconds: 120,
    defaultCategoryId: '', defaultPriority: 'Medium', markAsRead: true, isActive: true,
  })
  const [error, setError] = useState<string | null>(null)

  const accounts = useQuery({
    queryKey: ['inbound-email'],
    queryFn: async () => (await api.get<InboundEmailAccount[]>('/integrations/inbound-email')).data,
  })

  const categories = useQuery({
    queryKey: ['ticket-categories'],
    queryFn: async () => (await api.get<TicketCategory[]>('/ticket-categories')).data,
  })

  const create = useMutation({
    mutationFn: async () => api.post('/integrations/inbound-email', { ...form, defaultCategoryId: form.defaultCategoryId || null }),
    onSuccess: () => {
      setForm({ ...form, name: '', emailAddress: '', username: '', password: '' })
      queryClient.invalidateQueries({ queryKey: ['inbound-email'] })
    },
    onError: (cause) => setError(errorMessage(cause, 'No se pudo guardar el buzón.')),
  })

  const remove = useMutation({
    mutationFn: async (id: string) => api.delete(`/integrations/inbound-email/${id}`),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['inbound-email'] }),
  })

  return (
    <div className="max-w-3xl space-y-4">
      <Panel title="Buzones vigilados">
        {accounts.isLoading ? <Loading /> : (accounts.data?.length ?? 0) === 0 ? (
          <EmptyState title="Sin buzones" description="Conecte soporte@suempresa.com para que cada correo abra un ticket." />
        ) : (
          <ul className="divide-y" style={{ borderColor: 'var(--line)' }}>
            {accounts.data!.map((account) => (
              <li key={account.id} className="px-5 py-4">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <span className="text-[14px] font-bold">{account.name}</span>
                  <div className="flex items-center gap-2">
                    <Badge tone={account.isActive ? 'good' : 'neutral'}>{account.isActive ? 'Activo' : 'Pausado'}</Badge>
                    <Button variant="danger" onClick={() => remove.mutate(account.id)}><Trash2 size={13} /> Eliminar</Button>
                  </div>
                </div>
                <p className="mt-1 text-[12px]" style={{ color: 'var(--text-muted)' }}>
                  {account.emailAddress} · {account.host}:{account.port} · cada {account.pollIntervalSeconds}s
                </p>
                <p className="mt-1 text-[12px]" style={{ color: 'var(--text-muted)' }}>
                  Última revisión: {account.lastSyncAt ? formatDateTime(account.lastSyncAt) : 'aún no'}
                </p>
                {account.lastError && <p className="mt-1 text-[12px]" style={{ color: 'var(--color-alert)' }}>Error: {account.lastError}</p>}
              </li>
            ))}
          </ul>
        )}
      </Panel>

      <Panel title="Conectar un buzón IMAP">
        <form className="grid gap-4 px-5 py-5 sm:grid-cols-2" onSubmit={(e) => { e.preventDefault(); setError(null); create.mutate() }}>
          <Field label="Nombre" required><Input value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} required placeholder="Soporte ICARGY" /></Field>
          <Field label="Dirección" required><Input type="email" value={form.emailAddress} onChange={(e) => setForm({ ...form, emailAddress: e.target.value })} required placeholder="soporte@icargy.com" /></Field>
          <Field label="Servidor IMAP" required><Input value={form.host} onChange={(e) => setForm({ ...form, host: e.target.value })} required placeholder="imap.gmail.com" /></Field>
          <Field label="Puerto"><Input type="number" value={form.port} onChange={(e) => setForm({ ...form, port: Number(e.target.value) })} /></Field>
          <Field label="Usuario" required><Input value={form.username} onChange={(e) => setForm({ ...form, username: e.target.value })} required /></Field>
          <Field label="Contraseña" required hint="Con Gmail o Microsoft 365, use una contraseña de aplicación.">
            <Input type="password" value={form.password} onChange={(e) => setForm({ ...form, password: e.target.value })} required />
          </Field>
          <Field label="Carpeta"><Input value={form.folder} onChange={(e) => setForm({ ...form, folder: e.target.value })} /></Field>
          <Field label="Revisar cada (segundos)"><Input type="number" min={30} value={form.pollIntervalSeconds} onChange={(e) => setForm({ ...form, pollIntervalSeconds: Number(e.target.value) })} /></Field>
          <Combobox
            label="Categoría por defecto"
            value={form.defaultCategoryId}
            onChange={(next) => setForm({ ...form, defaultCategoryId: next })}
            options={[
              { value: '', label: 'Sin categoría' },
              ...(categories.data ?? []).map((category) => ({
                value: category.id,
                label: category.name,
                color: category.color ?? undefined,
              })),
            ]}
          />
          <Combobox
            label="Prioridad por defecto"
            value={form.defaultPriority}
            onChange={(next) => setForm({ ...form, defaultPriority: next })}
            options={[
              { value: 'Low', label: 'Baja' },
              { value: 'Medium', label: 'Media' },
              { value: 'High', label: 'Alta' },
              { value: 'Critical', label: 'Crítica' },
            ]}
          />

          {error && <div className="sm:col-span-2"><ErrorNote message={error} /></div>}

          <div className="flex justify-end sm:col-span-2">
            <Button type="submit" variant="primary" loading={create.isPending}><Plus size={14} /> Conectar buzón</Button>
          </div>
        </form>
      </Panel>
    </div>
  )
}

function ChatSection() {
  const queryClient = useQueryClient()
  const [form, setForm] = useState({ provider: 'Telegram', name: '', accessToken: '', phoneNumberId: '', verifyToken: '', defaultCategoryId: '' })
  const [created, setCreated] = useState<{ webhookUrl: string; verifyToken: string } | null>(null)
  const [error, setError] = useState<string | null>(null)

  const integrations = useQuery({
    queryKey: ['chat-integrations'],
    queryFn: async () => (await api.get<ChatIntegration[]>('/integrations/chat')).data,
  })

  const categories = useQuery({
    queryKey: ['ticket-categories'],
    queryFn: async () => (await api.get<TicketCategory[]>('/ticket-categories')).data,
  })

  const create = useMutation({
    mutationFn: async () =>
      (await api.post<{ webhookUrl: string; verifyToken: string }>('/integrations/chat', {
        ...form,
        defaultCategoryId: form.defaultCategoryId || null,
        phoneNumberId: form.phoneNumberId || null,
        verifyToken: form.verifyToken || null,
      })).data,
    onSuccess: (data) => {
      setCreated(data)
      setForm({ ...form, name: '', accessToken: '', phoneNumberId: '' })
      queryClient.invalidateQueries({ queryKey: ['chat-integrations'] })
    },
    onError: (cause) => setError(errorMessage(cause, 'No se pudo crear la integración.')),
  })

  const remove = useMutation({
    mutationFn: async (id: string) => api.delete(`/integrations/chat/${id}`),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['chat-integrations'] }),
  })

  return (
    <div className="max-w-3xl space-y-4">
      {created && (
        <Panel title="Registre esta URL en el proveedor">
          <div className="space-y-3 px-5 py-5">
            <CopyField label="URL del webhook" value={created.webhookUrl} />
            <CopyField label="Verify token" value={created.verifyToken} />
            <p className="text-[13px]" style={{ color: 'var(--text-muted)' }}>
              Telegram: llame a <code>setWebhook</code> del bot con esa URL.
              WhatsApp: péguela en la configuración de webhooks de su app de Meta junto al verify token.
            </p>
            <Button onClick={() => setCreated(null)}>Listo</Button>
          </div>
        </Panel>
      )}

      <Panel title="Conversaciones conectadas">
        {integrations.isLoading ? <Loading /> : (integrations.data?.length ?? 0) === 0 ? (
          <EmptyState title="Sin canales de chat" description="Conecte un bot de Telegram o un número de WhatsApp Business." />
        ) : (
          <ul className="divide-y" style={{ borderColor: 'var(--line)' }}>
            {integrations.data!.map((integration) => (
              <li key={integration.id} className="px-5 py-4">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <span className="text-[14px] font-bold">{integration.name}</span>
                  <div className="flex items-center gap-2">
                    <Badge tone="brand">{integration.provider}</Badge>
                    <Badge tone={integration.isActive ? 'good' : 'neutral'}>{integration.isActive ? 'Activo' : 'Pausado'}</Badge>
                    <Button variant="danger" onClick={() => remove.mutate(integration.id)}><Trash2 size={13} /> Eliminar</Button>
                  </div>
                </div>
                <p className="mt-1 break-all font-mono text-[12px]" style={{ color: 'var(--text-muted)' }}>{integration.webhookUrl}</p>
                {integration.lastMessageAt && (
                  <p className="mt-1 text-[12px]" style={{ color: 'var(--text-muted)' }}>
                    Último mensaje: {formatDateTime(integration.lastMessageAt)}
                  </p>
                )}
                {integration.lastError && <p className="mt-1 text-[12px]" style={{ color: 'var(--color-alert)' }}>Error: {integration.lastError}</p>}
              </li>
            ))}
          </ul>
        )}
      </Panel>

      <Panel title="Conectar un canal">
        <form className="grid gap-4 px-5 py-5 sm:grid-cols-2" onSubmit={(e) => { e.preventDefault(); setError(null); create.mutate() }}>
          <Combobox
            label="Proveedor"
            value={form.provider}
            onChange={(next) => setForm({ ...form, provider: next })}
            options={[
              { value: 'Telegram', label: 'Telegram' },
              { value: 'WhatsApp', label: 'WhatsApp (Cloud API)' },
            ]}
          />

          <Field label="Nombre" required><Input value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} required placeholder="Bot de soporte" /></Field>

          <div className="sm:col-span-2">
            <Field
              label={form.provider === 'Telegram' ? 'Token del bot' : 'Access token permanente'}
              required
              hint={form.provider === 'Telegram' ? 'El que entrega @BotFather.' : 'Token de la app de Meta con permiso whatsapp_business_messaging.'}
            >
              <Input type="password" value={form.accessToken} onChange={(e) => setForm({ ...form, accessToken: e.target.value })} required />
            </Field>
          </div>

          {form.provider === 'WhatsApp' && (
            <Field label="Phone number ID" required>
              <Input value={form.phoneNumberId} onChange={(e) => setForm({ ...form, phoneNumberId: e.target.value })} required />
            </Field>
          )}

          <Combobox
            label="Categoría por defecto"
            value={form.defaultCategoryId}
            onChange={(next) => setForm({ ...form, defaultCategoryId: next })}
            options={[
              { value: '', label: 'Sin categoría' },
              ...(categories.data ?? []).map((category) => ({
                value: category.id,
                label: category.name,
                color: category.color ?? undefined,
              })),
            ]}
          />

          {error && <div className="sm:col-span-2"><ErrorNote message={error} /></div>}

          <div className="flex justify-end sm:col-span-2">
            <Button type="submit" variant="primary" loading={create.isPending}><Plus size={14} /> Conectar</Button>
          </div>
        </form>
      </Panel>
    </div>
  )
}
