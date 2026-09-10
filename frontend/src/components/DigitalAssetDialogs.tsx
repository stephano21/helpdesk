import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Check, Copy, Eye, EyeOff, KeyRound, ShieldCheck, Trash2 } from 'lucide-react'
import { api, errorMessage } from '../lib/api'
import type {
  BillingCycle, CredentialKind, CredentialSummary, DigitalAssetDetail,
  DigitalAssetNode, DigitalAssetType, DigitalEnvironment, Employee, Paged,
} from '../lib/types'
import { billingCycleLabel, credentialKindLabel, environmentLabel, formatDate } from '../lib/format'
import { Badge, Button, ErrorNote, Field, Input, Textarea } from './ui'
import { Combobox, optionsFrom } from './Combobox'

/* ══════════════════ Alta y edición de nodos ══════════════════ */

interface NodeForm {
  name: string
  typeId: string
  parentId: string
  identifier: string
  url: string
  provider: string
  region: string
  environment: DigitalEnvironment
  isPaid: boolean
  cost: string
  currency: string
  billingCycle: BillingCycle
  renewsAt: string
  paymentMethod: string
  ownerEmployeeId: string
  notes: string
}

export function DigitalAssetDialog({ asset, parentId, types, tree, onClose, onSaved }: {
  asset?: DigitalAssetDetail
  parentId?: string | null
  types: DigitalAssetType[]
  tree: DigitalAssetNode[]
  onClose: () => void
  onSaved: (id: string) => void
}) {
  const queryClient = useQueryClient()
  const [form, setForm] = useState<NodeForm>(() => ({
    name: asset?.name ?? '',
    typeId: asset?.typeId ?? types[0]?.id ?? '',
    parentId: asset?.parentId ?? parentId ?? '',
    identifier: asset?.identifier ?? '',
    url: asset?.url ?? '',
    provider: asset?.provider ?? '',
    region: asset?.region ?? '',
    environment: asset?.environment ?? 'NotApplicable',
    isPaid: asset?.isPaid ?? false,
    cost: asset?.cost != null ? String(asset.cost) : '',
    currency: asset?.currency ?? 'USD',
    billingCycle: asset?.billingCycle ?? 'None',
    renewsAt: asset?.renewsAt ?? '',
    paymentMethod: asset?.paymentMethod ?? '',
    ownerEmployeeId: asset?.ownerEmployeeId ?? '',
    notes: asset?.notes ?? '',
  }))
  const [error, setError] = useState<string | null>(null)

  const employees = useQuery({
    queryKey: ['employees-all'],
    queryFn: async () => (await api.get<Paged<Employee>>('/employees', { params: { pageSize: 200 } })).data.items,
  })

  const isEdit = Boolean(asset)
  const tipo = types.find((t) => t.id === form.typeId)
  const update = (patch: Partial<NodeForm>) => setForm({ ...form, ...patch })

  // Al mover un nodo no puede elegirse a sí mismo ni a su propia descendencia como padre.
  const descendientes = new Set<string>()
  if (asset) {
    descendientes.add(asset.id)
    let cambió = true
    while (cambió) {
      cambió = false
      for (const n of tree) {
        if (n.parentId && descendientes.has(n.parentId) && !descendientes.has(n.id)) {
          descendientes.add(n.id)
          cambió = true
        }
      }
    }
  }

  const save = useMutation({
    mutationFn: async () => {
      const body = {
        name: form.name,
        typeId: form.typeId,
        parentId: form.parentId || null,
        identifier: form.identifier || null,
        url: form.url || null,
        provider: form.provider || null,
        region: form.region || null,
        environment: form.environment,
        isPaid: form.isPaid,
        cost: form.isPaid && form.cost ? Number(form.cost) : null,
        currency: form.currency,
        billingCycle: form.isPaid ? form.billingCycle : 'None',
        renewsAt: form.isPaid && form.renewsAt ? form.renewsAt : null,
        paymentMethod: form.paymentMethod || null,
        ownerEmployeeId: form.ownerEmployeeId || null,
        notes: form.notes || null,
        isActive: true,
      }

      if (asset) {
        await api.put(`/digital-assets/${asset.id}`, body)
        // El padre se cambia por su propio endpoint, que valida que no se forme un ciclo.
        if ((asset.parentId ?? '') !== form.parentId) {
          await api.post(`/digital-assets/${asset.id}/move`, { parentId: form.parentId || null })
        }
        return asset.id
      }

      const { data } = await api.post<{ id: string }>('/digital-assets', body)
      return data.id
    },
    onSuccess: (id) => {
      queryClient.invalidateQueries({ queryKey: ['digital-assets'] })
      onSaved(id)
      onClose()
    },
    onError: (cause) => setError(errorMessage(cause, 'No se pudo guardar el nodo.')),
  })

  return (
    <div className="fixed inset-0 z-50 flex items-start justify-center overflow-y-auto bg-black/50 p-4 py-10">
      <div className="panel w-full max-w-2xl">
        <header className="border-b px-5 py-4" style={{ borderColor: 'var(--line)' }}>
          <h2 className="text-[17px] font-bold">{isEdit ? `Editar ${asset!.name}` : 'Nuevo nodo'}</h2>
          <p className="text-[12px]" style={{ color: 'var(--text-muted)' }}>
            Cuelgue el nodo de donde vive de verdad: una instancia dentro de su región, un sitio
            dentro de su instancia. Esa ruta es la que responde después «¿dónde está esto?».
          </p>
        </header>

        <form className="grid gap-4 px-5 py-5 sm:grid-cols-2" onSubmit={(e) => { e.preventDefault(); setError(null); save.mutate() }}>
          <Combobox
            label="Tipo"
            required
            value={form.typeId}
            onChange={(next) => update({ typeId: next })}
            options={types.map((t) => ({ value: t.id, label: t.name, hint: t.code }))}
            searchPlaceholder="Cuenta, región, sitio…"
          />

          <Combobox
            label="Cuelga de"
            hint="Vacío lo deja en la raíz del inventario."
            value={form.parentId}
            onChange={(next) => update({ parentId: next })}
            searchPlaceholder="Buscar por nombre o ruta…"
            options={[
              { value: '', label: 'Raíz del inventario' },
              ...tree
                .filter((n) => !descendientes.has(n.id))
                .map((n) => ({ value: n.id, label: n.name, hint: n.path })),
            ]}
          />

          <div className="sm:col-span-2">
            <Field label="Nombre" required>
              <Input value={form.name} onChange={(e) => update({ name: e.target.value })} required autoFocus />
            </Field>
          </div>

          <Field label={tipo?.identifierLabel ?? 'Identificador'} hint="Lo que usa el proveedor para nombrarlo.">
            <Input value={form.identifier} onChange={(e) => update({ identifier: e.target.value })} />
          </Field>
          <Field label="URL">
            <Input value={form.url} onChange={(e) => update({ url: e.target.value })} placeholder="https://…" />
          </Field>

          <Field label="Proveedor" hint="AWS, Google, Cloudflare, Microsoft…">
            <Input value={form.provider} onChange={(e) => update({ provider: e.target.value })} />
          </Field>
          <Field label="Región o zona">
            <Input value={form.region} onChange={(e) => update({ region: e.target.value })} placeholder="us-east-1" />
          </Field>

          <Combobox
            label="Entorno"
            value={form.environment}
            onChange={(next) => update({ environment: next as DigitalEnvironment })}
            options={optionsFrom(environmentLabel)}
          />
          <Combobox
            label="Responsable"
            value={form.ownerEmployeeId}
            onChange={(next) => update({ ownerEmployeeId: next })}
            options={[
              { value: '', label: 'Sin asignar' },
              ...(employees.data ?? []).map((e) => ({ value: e.id, label: e.fullName, hint: e.position ?? undefined })),
            ]}
          />

          <div className="sm:col-span-2 rounded-sm border p-3" style={{ borderColor: 'var(--line)' }}>
            <label className="flex cursor-pointer items-start gap-2.5">
              <input type="checkbox" className="mt-0.5" checked={form.isPaid} onChange={(e) => update({ isPaid: e.target.checked })} />
              <span>
                <span className="block text-[13px] font-semibold">Es un servicio de pago</span>
                <span className="block text-[12px]" style={{ color: 'var(--text-muted)' }}>
                  Registra el costo y la renovación, y aparece en el aviso de vencimientos.
                </span>
              </span>
            </label>

            {form.isPaid && (
              <div className="mt-3 grid gap-3 border-t pt-3 sm:grid-cols-2" style={{ borderColor: 'var(--line)' }}>
                <Field label="Costo">
                  <Input type="number" step="0.01" min="0" value={form.cost} onChange={(e) => update({ cost: e.target.value })} />
                </Field>
                <Combobox
                  label="Periodicidad"
                  value={form.billingCycle}
                  onChange={(next) => update({ billingCycle: next as BillingCycle })}
                  options={optionsFrom(billingCycleLabel)}
                />
                <Field label="Próxima renovación">
                  <Input type="date" value={form.renewsAt} onChange={(e) => update({ renewsAt: e.target.value })} />
                </Field>
                <Field label="Forma de pago">
                  <Input value={form.paymentMethod} onChange={(e) => update({ paymentMethod: e.target.value })} placeholder="Tarjeta corporativa ****4417" />
                </Field>
              </div>
            )}
          </div>

          <div className="sm:col-span-2">
            <Field label="Notas">
              <Textarea rows={3} value={form.notes} onChange={(e) => update({ notes: e.target.value })} />
            </Field>
          </div>

          {error && <div className="sm:col-span-2"><ErrorNote message={error} /></div>}

          <div className="flex justify-end gap-2 sm:col-span-2">
            <Button type="button" onClick={onClose}>Cancelar</Button>
            <Button type="submit" variant="primary" loading={save.isPending}>
              {isEdit ? 'Guardar cambios' : 'Crear nodo'}
            </Button>
          </div>
        </form>
      </div>
    </div>
  )
}

/* ══════════════════ Credenciales ══════════════════ */

export function CredentialDialog({ assetId, credential, onClose, onSaved }: {
  assetId: string
  credential?: CredentialSummary
  onClose: () => void
  onSaved: () => void
}) {
  const [form, setForm] = useState({
    label: credential?.label ?? '',
    kind: credential?.kind ?? ('UserPassword' as CredentialKind),
    username: credential?.username ?? '',
    secret: '',
    url: credential?.url ?? '',
    notes: credential?.notes ?? '',
    hasTwoFactor: credential?.hasTwoFactor ?? false,
    twoFactorNotes: credential?.twoFactorNotes ?? '',
    expiresAt: credential?.expiresAt ?? '',
  })
  const [error, setError] = useState<string | null>(null)
  const isEdit = Boolean(credential)

  const save = useMutation({
    mutationFn: async () => {
      const body = { ...form, secret: form.secret || null, expiresAt: form.expiresAt || null }
      return credential
        ? api.put(`/digital-assets/credentials/${credential.id}`, body)
        : api.post(`/digital-assets/${assetId}/credentials`, body)
    },
    onSuccess: () => { onSaved(); onClose() },
    onError: (cause) => setError(errorMessage(cause, 'No se pudo guardar la credencial.')),
  })

  return (
    <div className="fixed inset-0 z-50 flex items-start justify-center overflow-y-auto bg-black/50 p-4 py-10">
      <div className="panel w-full max-w-lg">
        <header className="border-b px-5 py-4" style={{ borderColor: 'var(--line)' }}>
          <h2 className="text-[17px] font-bold">{isEdit ? 'Editar credencial' : 'Nueva credencial'}</h2>
          <p className="text-[12px]" style={{ color: 'var(--text-muted)' }}>
            El secreto se guarda cifrado y sólo se puede ver pidiéndolo expresamente; cada vez que
            alguien lo hace queda registrado.
          </p>
        </header>

        <form className="grid gap-4 px-5 py-5 sm:grid-cols-2" onSubmit={(e) => { e.preventDefault(); setError(null); save.mutate() }}>
          <div className="sm:col-span-2">
            <Field label="Para qué es" required>
              <Input value={form.label} onChange={(e) => setForm({ ...form, label: e.target.value })} required placeholder="Consola AWS · usuario root" />
            </Field>
          </div>

          <Combobox
            label="Tipo"
            value={form.kind}
            onChange={(next) => setForm({ ...form, kind: next as CredentialKind })}
            options={optionsFrom(credentialKindLabel)}
          />
          <Field label="Usuario o identificador">
            <Input value={form.username} onChange={(e) => setForm({ ...form, username: e.target.value })} autoComplete="off" />
          </Field>

          <div className="sm:col-span-2">
            <Field
              label="Secreto"
              required={!isEdit}
              hint={isEdit ? 'Déjelo vacío para conservar el actual. Si escribe uno nuevo se marca como rotada hoy.' : undefined}
            >
              <Input
                type="password"
                value={form.secret}
                onChange={(e) => setForm({ ...form, secret: e.target.value })}
                required={!isEdit}
                autoComplete="new-password"
              />
            </Field>
          </div>

          <Field label="URL donde se usa">
            <Input value={form.url} onChange={(e) => setForm({ ...form, url: e.target.value })} />
          </Field>
          <Field label="Vence el" hint="Para claves y certificados con caducidad.">
            <Input type="date" value={form.expiresAt} onChange={(e) => setForm({ ...form, expiresAt: e.target.value })} />
          </Field>

          <div className="sm:col-span-2 rounded-sm border p-3" style={{ borderColor: 'var(--line)' }}>
            <label className="flex cursor-pointer items-center gap-2.5">
              <input type="checkbox" checked={form.hasTwoFactor} onChange={(e) => setForm({ ...form, hasTwoFactor: e.target.checked })} />
              <span className="text-[13px] font-semibold">Tiene segundo factor</span>
            </label>
            {form.hasTwoFactor && (
              <div className="mt-3">
                <Field label="Dónde está el segundo factor" hint="Quién lo tiene y en qué dispositivo. No guarde aquí los códigos.">
                  <Input value={form.twoFactorNotes} onChange={(e) => setForm({ ...form, twoFactorNotes: e.target.value })} placeholder="YubiKey en la caja fuerte" />
                </Field>
              </div>
            )}
          </div>

          <div className="sm:col-span-2">
            <Field label="Notas">
              <Textarea rows={2} value={form.notes} onChange={(e) => setForm({ ...form, notes: e.target.value })} />
            </Field>
          </div>

          {error && <div className="sm:col-span-2"><ErrorNote message={error} /></div>}

          <div className="flex justify-end gap-2 sm:col-span-2">
            <Button type="button" onClick={onClose}>Cancelar</Button>
            <Button type="submit" variant="primary" loading={save.isPending}>Guardar</Button>
          </div>
        </form>
      </div>
    </div>
  )
}

/** Fila de credencial con revelado bajo demanda. El secreto se oculta solo al minuto. */
export function CredentialRow({ credential, onEdit, onDeleted, canDelete }: {
  credential: CredentialSummary
  onEdit: () => void
  onDeleted: () => void
  canDelete: boolean
}) {
  const [secret, setSecret] = useState<string | null>(null)
  const [copied, setCopied] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const reveal = useMutation({
    mutationFn: async () => (await api.post<{ secret: string }>(`/digital-assets/credentials/${credential.id}/reveal`)).data,
    onSuccess: (data) => {
      setSecret(data.secret)
      // Se oculta solo: una contraseña no debería quedar a la vista en una pantalla compartida.
      setTimeout(() => setSecret(null), 60_000)
    },
    onError: (cause) => setError(errorMessage(cause, 'No se pudo revelar la credencial.')),
  })

  const remove = useMutation({
    mutationFn: async () => api.delete(`/digital-assets/credentials/${credential.id}`),
    onSuccess: onDeleted,
  })

  const vencida = credential.expiresAt && new Date(credential.expiresAt) < new Date()

  return (
    <li className="px-4 py-3">
      <div className="flex flex-wrap items-start justify-between gap-2">
        <div className="min-w-0">
          <span className="flex flex-wrap items-center gap-2">
            <KeyRound size={14} style={{ color: 'var(--text-muted)' }} aria-hidden />
            <span className="text-[13px] font-bold">{credential.label}</span>
            <Badge>{credentialKindLabel[credential.kind]}</Badge>
            {credential.hasTwoFactor && <Badge tone="good"><ShieldCheck size={10} /> 2FA</Badge>}
            {vencida && <Badge tone="critical" withIcon>Vencida</Badge>}
          </span>
          {credential.username && (
            <span className="mt-0.5 block font-mono text-[12px]" style={{ color: 'var(--text-muted)' }}>
              {credential.username}
            </span>
          )}
        </div>

        <div className="flex shrink-0 gap-2">
          <Button onClick={() => (secret ? setSecret(null) : reveal.mutate())} loading={reveal.isPending}>
            {secret ? <><EyeOff size={13} /> Ocultar</> : <><Eye size={13} /> Ver</>}
          </Button>
          <Button onClick={onEdit}>Editar</Button>
          {canDelete && (
            <Button
              variant="danger"
              title="Inactivar la credencial"
              loading={remove.isPending}
              onClick={() => {
                if (confirm(`¿Inactivar «${credential.label}»? Deja de listarse, pero se conserva y `
                  + 'se puede restaurar desde la papelera.')) remove.mutate()
              }}
            >
              <Trash2 size={13} />
            </Button>
          )}
        </div>
      </div>

      {secret && (
        <div
          className="mt-2 flex items-center gap-2 rounded-sm border px-3 py-2"
          style={{ borderColor: 'var(--brand)', background: 'color-mix(in oklab, var(--brand) 6%, transparent)' }}
        >
          <code className="min-w-0 flex-1 break-all font-mono text-[13px]">{secret}</code>
          <Button
            onClick={async () => {
              await navigator.clipboard.writeText(secret)
              setCopied(true)
              setTimeout(() => setCopied(false), 2000)
            }}
          >
            {copied ? <><Check size={13} /> Copiado</> : <><Copy size={13} /> Copiar</>}
          </Button>
        </div>
      )}

      {secret && (
        <p className="mt-1 text-[11px]" style={{ color: 'var(--text-muted)' }}>
          Se oculta solo en un minuto. Esta consulta quedó registrada.
        </p>
      )}

      {error && <div className="mt-2"><ErrorNote message={error} /></div>}

      <p className="mt-1.5 text-[11px]" style={{ color: 'var(--text-muted)' }}>
        {credential.rotatedAt && `Rotada el ${formatDate(credential.rotatedAt)}. `}
        {credential.expiresAt && `Vence el ${formatDate(credential.expiresAt)}. `}
        {credential.revealCount > 0
          ? `Consultada ${credential.revealCount} vez(ces); la última, ${credential.lastRevealedBy}.`
          : 'Nunca se ha consultado.'}
      </p>
      {credential.twoFactorNotes && (
        <p className="mt-1 text-[11px]" style={{ color: 'var(--text-muted)' }}>
          Segundo factor: {credential.twoFactorNotes}
        </p>
      )}
    </li>
  )
}
