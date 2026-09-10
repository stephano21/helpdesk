import { useMemo, useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import {
  AppWindow, Box, Building2, ChevronRight, Database, ExternalLink, Folder, GitBranch,
  Globe, GlobeLock, HardDrive, KeyRound, ListTree, Mail, Monitor, Network, Pencil, Plug,
  Plus, Receipt, RotateCcw, Search, Server, ShieldCheck, Smartphone, Trash2,
} from 'lucide-react'
import { api, errorMessage } from '../lib/api'
import type {
  CredentialSummary, DeletedCredential, DeletedDigitalAsset, DigitalAssetDetail, DigitalAssetNode,
  DigitalAssetSearchResult, DigitalAssetType, UpcomingExpiry,
} from '../lib/types'
import { billingCycleLabel, environmentLabel, formatDate, formatDateTime, formatMoney } from '../lib/format'
import { Badge, Button, EmptyState, ErrorNote, Eyebrow, Input, Loading, PageHeader, Panel } from '../components/ui'
import { CredentialDialog, CredentialRow, DigitalAssetDialog } from '../components/DigitalAssetDialogs'
import { useAuth } from '../lib/auth'

/** Los tipos traen el nombre del icono; aquí se resuelve al componente. */
const icons: Record<string, typeof Box> = {
  building: Building2, receipt: Receipt, globe: Globe, folder: Folder, server: Server,
  database: Database, 'hard-drive': HardDrive, network: Network, 'globe-lock': GlobeLock,
  'list-tree': ListTree, monitor: Monitor, 'app-window': AppWindow, plug: Plug,
  smartphone: Smartphone, 'git-branch': GitBranch, mail: Mail, 'shield-check': ShieldCheck,
  'key-round': KeyRound, box: Box,
}

const NodeIcon = ({ name, size = 15 }: { name: string | null; size?: number }) => {
  const Icon = icons[name ?? 'box'] ?? Box
  return <Icon size={size} className="shrink-0" style={{ color: 'var(--text-muted)' }} aria-hidden />
}

const environmentTone: Record<string, 'neutral' | 'good' | 'warning' | 'brand'> = {
  Production: 'brand', Staging: 'warning', Development: 'neutral', NotApplicable: 'neutral',
}

export default function DigitalAssetsPage() {
  const queryClient = useQueryClient()
  const { isCompanyAdmin } = useAuth()
  const [viendoPapelera, setViendoPapelera] = useState(false)
  const [selectedId, setSelectedId] = useState<string | null>(null)
  const [query, setQuery] = useState('')
  const [expanded, setExpanded] = useState<Set<string>>(new Set())
  const [creating, setCreating] = useState<{ parentId: string | null } | null>(null)
  const [editing, setEditing] = useState<DigitalAssetDetail | null>(null)

  const types = useQuery({
    queryKey: ['digital-asset-types'],
    queryFn: async () => (await api.get<DigitalAssetType[]>('/digital-asset-types')).data,
  })

  const tree = useQuery({
    queryKey: ['digital-assets'],
    queryFn: async () => (await api.get<DigitalAssetNode[]>('/digital-assets')).data,
  })

  const search = useQuery({
    queryKey: ['digital-assets-search', query],
    queryFn: async () =>
      (await api.get<DigitalAssetSearchResult[]>('/digital-assets/search', { params: { q: query } })).data,
    enabled: query.trim().length >= 2,
  })

  const expiring = useQuery({
    queryKey: ['digital-assets-expiring'],
    queryFn: async () => (await api.get<UpcomingExpiry[]>('/digital-assets/expiring', { params: { days: 90 } })).data,
  })

  const byParent = useMemo(() => {
    const map = new Map<string | null, DigitalAssetNode[]>()
    for (const node of tree.data ?? []) {
      const key = node.parentId
      map.set(key, [...(map.get(key) ?? []), node])
    }
    return map
  }, [tree.data])

  function toggle(id: string) {
    setExpanded((current) => {
      const next = new Set(current)
      if (next.has(id)) next.delete(id)
      else next.add(id)
      return next
    })
  }

  /** Al abrir un resultado de búsqueda se despliega toda su rama para verlo en contexto. */
  function openNode(id: string) {
    setSelectedId(id)
    const nodes = tree.data ?? []
    const path = new Set(expanded)
    let current = nodes.find((n) => n.id === id)
    while (current?.parentId) {
      path.add(current.parentId)
      current = nodes.find((n) => n.id === current!.parentId)
    }
    setExpanded(path)
  }

  const buscando = query.trim().length >= 2

  return (
    <>
      <PageHeader
        eyebrow="Infraestructura"
        title="Inventario digital"
        description="Cuentas, servicios, sitios y aplicaciones, organizados por dónde viven de verdad."
        actions={
          <>
            {isCompanyAdmin && (
              <Button onClick={() => setViendoPapelera((v) => !v)}>
                <Trash2 size={14} /> {viendoPapelera ? 'Volver al árbol' : 'Papelera'}
              </Button>
            )}
            <Button variant="primary" onClick={() => setCreating({ parentId: null })}>
              <Plus size={14} /> Nuevo nodo
            </Button>
          </>
        }
      />

      <div className="relative mb-4 max-w-2xl" hidden={viendoPapelera}>
        <Search size={15} className="absolute left-2.5 top-1/2 -translate-y-1/2" style={{ color: 'var(--text-muted)' }} aria-hidden />
        <Input
          placeholder="Buscar un sitio, una app, una instancia, una región…"
          value={query}
          onChange={(e) => setQuery(e.target.value)}
          style={{ paddingLeft: 30 }}
          aria-label="Buscar en el inventario digital"
        />
      </div>

      {viendoPapelera ? (
        <Papelera onRestored={() => queryClient.invalidateQueries({ queryKey: ['digital-assets'] })} />
      ) : buscando ? (
        <Panel title={`Resultados para «${query}»`}>
          {search.isLoading ? <Loading /> : (search.data?.length ?? 0) === 0 ? (
            <EmptyState title="Sin coincidencias" description="Pruebe con el nombre del sitio, el dominio, un ID de instancia o una región." />
          ) : (
            <ul className="divide-y" style={{ borderColor: 'var(--line)' }}>
              {search.data!.map((r) => (
                <li key={r.id}>
                  <button
                    type="button"
                    onClick={() => { setQuery(''); openNode(r.id) }}
                    className="flex w-full items-start gap-3 px-4 py-3 text-left transition-colors hover:bg-[color-mix(in_oklab,var(--brand)_5%,transparent)]"
                  >
                    <span className="mt-0.5"><NodeIcon name={r.icon} /></span>
                    <span className="min-w-0 flex-1">
                      <span className="flex flex-wrap items-center gap-2">
                        <span className="text-[13px] font-bold">{r.name}</span>
                        <Badge>{r.typeName}</Badge>
                        {r.environment !== 'NotApplicable' && (
                          <Badge tone={environmentTone[r.environment]}>{environmentLabel[r.environment]}</Badge>
                        )}
                        {r.credentialCount > 0 && (
                          <span className="flex items-center gap-1 text-[11px]" style={{ color: 'var(--text-muted)' }}>
                            <KeyRound size={11} /> {r.credentialCount}
                          </span>
                        )}
                      </span>
                      {/* La ruta es la respuesta: dice en qué cuenta y región vive. */}
                      <span className="mt-0.5 block text-[12px]" style={{ color: 'var(--text-muted)' }}>{r.path}</span>
                      {r.identifier && (
                        <span className="mt-0.5 block font-mono text-[11px]" style={{ color: 'var(--text-muted)' }}>{r.identifier}</span>
                      )}
                    </span>
                  </button>
                </li>
              ))}
            </ul>
          )}
        </Panel>
      ) : (
        <div className="grid gap-4 lg:grid-cols-[340px_1fr]">
          <div className="space-y-4">
            <Panel title="Árbol">
              {tree.isLoading ? <Loading /> : (tree.data?.length ?? 0) === 0 ? (
                <EmptyState
                  title="Inventario vacío"
                  description="Empiece por una cuenta de proveedor y vaya colgando sus regiones, servidores y sitios."
                  action={<Button variant="primary" onClick={() => setCreating({ parentId: null })}>Crear el primer nodo</Button>}
                />
              ) : (
                <ul className="max-h-[640px] overflow-y-auto py-1">
                  {(byParent.get(null) ?? []).map((node) => (
                    <TreeBranch
                      key={node.id}
                      node={node}
                      byParent={byParent}
                      expanded={expanded}
                      selectedId={selectedId}
                      onToggle={toggle}
                      onSelect={setSelectedId}
                    />
                  ))}
                </ul>
              )}
            </Panel>

            {(expiring.data?.length ?? 0) > 0 && (
              <Panel title="Vence pronto">
                <ul className="divide-y" style={{ borderColor: 'var(--line)' }}>
                  {expiring.data!.slice(0, 6).map((e, i) => (
                    <li key={`${e.assetId}-${i}`} className="px-4 py-2.5">
                      <button type="button" onClick={() => openNode(e.assetId)} className="w-full text-left">
                        <span className="flex items-center justify-between gap-2">
                          <span className="truncate text-[13px] font-semibold">{e.assetName}</span>
                          <Badge tone={e.daysLeft <= 15 ? 'critical' : e.daysLeft <= 45 ? 'warning' : 'neutral'} withIcon={e.daysLeft <= 45}>
                            {e.daysLeft} d
                          </Badge>
                        </span>
                        <span className="block text-[11px]" style={{ color: 'var(--text-muted)' }}>
                          {e.kind}: {e.detail} · {formatDate(e.date)}
                          {e.cost != null && ` · ${formatMoney(e.cost)}`}
                        </span>
                      </button>
                    </li>
                  ))}
                </ul>
              </Panel>
            )}
          </div>

          {selectedId ? (
            <NodeDetail
              key={selectedId}
              assetId={selectedId}
              types={types.data ?? []}
              tree={tree.data ?? []}
              canDelete={isCompanyAdmin}
              onNavigate={openNode}
              onAddChild={(parentId) => setCreating({ parentId })}
              onEdit={setEditing}
              onDeleted={() => {
                setSelectedId(null)
                queryClient.invalidateQueries({ queryKey: ['digital-assets'] })
              }}
            />
          ) : (
            <Panel>
              <EmptyState
                title="Elija un nodo del árbol"
                description="O busque arriba por el nombre de un sitio, un dominio, un ID de instancia o una región; el resultado le dirá en qué cuenta vive."
              />
            </Panel>
          )}
        </div>
      )}

      {creating && (
        <DigitalAssetDialog
          parentId={creating.parentId}
          types={types.data ?? []}
          tree={tree.data ?? []}
          onClose={() => setCreating(null)}
          onSaved={openNode}
        />
      )}

      {editing && (
        <DigitalAssetDialog
          asset={editing}
          types={types.data ?? []}
          tree={tree.data ?? []}
          onClose={() => setEditing(null)}
          onSaved={openNode}
        />
      )}
    </>
  )
}

function TreeBranch({ node, byParent, expanded, selectedId, onToggle, onSelect }: {
  node: DigitalAssetNode
  byParent: Map<string | null, DigitalAssetNode[]>
  expanded: Set<string>
  selectedId: string | null
  onToggle: (id: string) => void
  onSelect: (id: string) => void
}) {
  const children = byParent.get(node.id) ?? []
  const isOpen = expanded.has(node.id)
  const isSelected = selectedId === node.id

  return (
    <li>
      <div
        className="flex items-center gap-1 pr-2 transition-colors"
        style={{
          paddingLeft: 8 + node.depth * 14,
          background: isSelected ? 'color-mix(in oklab, var(--brand) 10%, transparent)' : undefined,
        }}
      >
        {children.length > 0 ? (
          <button
            type="button"
            onClick={() => onToggle(node.id)}
            aria-label={isOpen ? `Contraer ${node.name}` : `Desplegar ${node.name}`}
            aria-expanded={isOpen}
            className="shrink-0 rounded-sm p-1 hover:bg-[color-mix(in_oklab,var(--brand)_12%,transparent)]"
          >
            <ChevronRight
              size={13}
              style={{ color: 'var(--text-muted)', transform: isOpen ? 'rotate(90deg)' : undefined, transition: 'transform 120ms' }}
              aria-hidden
            />
          </button>
        ) : <span className="w-[21px] shrink-0" />}

        <button
          type="button"
          onClick={() => onSelect(node.id)}
          className="flex min-w-0 flex-1 items-center gap-2 py-1.5 text-left"
        >
          <NodeIcon name={node.icon} size={14} />
          <span className="truncate text-[13px]" style={{ fontWeight: isSelected ? 700 : 400 }}>{node.name}</span>
          {node.credentialCount > 0 && (
            <KeyRound size={11} className="shrink-0" style={{ color: 'var(--text-muted)' }} aria-label="tiene credenciales" />
          )}
        </button>
      </div>

      {isOpen && children.length > 0 && (
        <ul>
          {children.map((child) => (
            <TreeBranch
              key={child.id}
              node={child}
              byParent={byParent}
              expanded={expanded}
              selectedId={selectedId}
              onToggle={onToggle}
              onSelect={onSelect}
            />
          ))}
        </ul>
      )}
    </li>
  )
}

/**
 * Papelera del inventario digital. Inactivar no borra, así que lo retirado sigue aquí y se puede
 * devolver: una rama vuelve completa —con sus credenciales— tal como se fue.
 */
function Papelera({ onRestored }: { onRestored: () => void }) {
  const queryClient = useQueryClient()
  const [error, setError] = useState<string | null>(null)

  const papelera = useQuery({
    queryKey: ['digital-assets', 'papelera'],
    queryFn: async () =>
      (await api.get<{ nodes: DeletedDigitalAsset[]; credentials: DeletedCredential[] }>(
        '/digital-assets/deleted')).data,
  })

  const restaurar = useMutation({
    mutationFn: async ({ id, esCredencial }: { id: string; esCredencial: boolean }) =>
      api.post(`/digital-assets/${esCredencial ? `credentials/${id}` : id}/restore`),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['digital-assets', 'papelera'] })
      onRestored()
    },
    onError: (cause) => setError(errorMessage(cause, 'No se pudo restaurar.')),
  })

  if (papelera.isLoading) return <Panel><Loading /></Panel>

  const nodos = papelera.data?.nodes ?? []
  const credenciales = papelera.data?.credentials ?? []
  // Los que cayeron dentro de una rama se restauran con su raíz; ofrecerlos sueltos confunde.
  const raices = nodos.filter((n) => !n.parentAlsoDeleted)
  const arrastrados = nodos.length - raices.length

  if (nodos.length === 0 && credenciales.length === 0)
    return (
      <Panel>
        <EmptyState
          title="La papelera está vacía"
          description="Aquí aparece lo que se inactiva del inventario digital. Nada se borra de la base: siempre se puede devolver."
        />
      </Panel>
    )

  return (
    <div className="space-y-4">
      {error && <ErrorNote message={error} />}

      {raices.length > 0 && (
        <Panel title={`Nodos inactivados (${raices.length})`}>
          {arrastrados > 0 && (
            <p className="border-b px-4 py-2 text-[12px]" style={{ borderColor: 'var(--line)', color: 'var(--text-muted)' }}>
              {arrastrados} nodo(s) más quedaron dentro de estas ramas y vuelven con ellas.
            </p>
          )}
          <ul className="divide-y" style={{ borderColor: 'var(--line)' }}>
            {raices.map((n) => (
              <li key={n.id} className="flex flex-wrap items-center justify-between gap-3 px-4 py-3">
                <div className="min-w-0">
                  <span className="flex flex-wrap items-center gap-2">
                    <span className="text-[13px] font-bold">{n.name}</span>
                    <Badge>{n.typeName}</Badge>
                    {n.credentials > 0 && <Badge tone="warning">{n.credentials} credencial(es)</Badge>}
                  </span>
                  <span className="mt-0.5 block truncate text-[11px]" style={{ color: 'var(--text-muted)' }}>
                    {n.path} · inactivado el {formatDateTime(n.deletedAt)}
                  </span>
                </div>
                <Button
                  loading={restaurar.isPending}
                  onClick={() => restaurar.mutate({ id: n.id, esCredencial: false })}
                >
                  <RotateCcw size={13} /> Restaurar
                </Button>
              </li>
            ))}
          </ul>
        </Panel>
      )}

      {credenciales.length > 0 && (
        <Panel title={`Credenciales inactivadas (${credenciales.length})`}>
          <p className="border-b px-4 py-2 text-[12px]" style={{ borderColor: 'var(--line)', color: 'var(--text-muted)' }}>
            De nodos que siguen activos. El secreto se conserva cifrado.
          </p>
          <ul className="divide-y" style={{ borderColor: 'var(--line)' }}>
            {credenciales.map((c) => (
              <li key={c.id} className="flex flex-wrap items-center justify-between gap-3 px-4 py-3">
                <div className="min-w-0">
                  <span className="flex flex-wrap items-center gap-2">
                    <KeyRound size={14} style={{ color: 'var(--text-muted)' }} aria-hidden />
                    <span className="text-[13px] font-bold">{c.label}</span>
                  </span>
                  <span className="mt-0.5 block truncate text-[11px]" style={{ color: 'var(--text-muted)' }}>
                    {c.assetPath} · inactivada el {formatDateTime(c.deletedAt)}
                  </span>
                </div>
                <Button
                  loading={restaurar.isPending}
                  onClick={() => restaurar.mutate({ id: c.id, esCredencial: true })}
                >
                  <RotateCcw size={13} /> Restaurar
                </Button>
              </li>
            ))}
          </ul>
        </Panel>
      )}
    </div>
  )
}

function NodeDetail({ assetId, types, tree, canDelete, onNavigate, onAddChild, onEdit, onDeleted }: {
  assetId: string
  types: DigitalAssetType[]
  tree: DigitalAssetNode[]
  canDelete: boolean
  onNavigate: (id: string) => void
  onAddChild: (parentId: string) => void
  onEdit: (asset: DigitalAssetDetail) => void
  onDeleted: () => void
}) {
  const queryClient = useQueryClient()
  const [credentialDialog, setCredentialDialog] = useState<{ credential?: CredentialSummary } | null>(null)
  const [error, setError] = useState<string | null>(null)

  const detail = useQuery({
    queryKey: ['digital-asset', assetId],
    queryFn: async () => (await api.get<DigitalAssetDetail>(`/digital-assets/${assetId}`)).data,
  })

  const invalidate = () => {
    queryClient.invalidateQueries({ queryKey: ['digital-asset', assetId] })
    queryClient.invalidateQueries({ queryKey: ['digital-assets'] })
  }

  const remove = useMutation({
    mutationFn: async (confirmBranch: boolean) =>
      api.delete(`/digital-assets/${assetId}`, { params: { confirmBranch } }),
    onSuccess: onDeleted,
    onError: (cause) => setError(errorMessage(cause, 'No se pudo inactivar el nodo.')),
  })

  if (detail.isLoading || !detail.data) return <Panel><Loading /></Panel>
  const node = detail.data

  return (
    <div className="space-y-4">
      <Panel>
        <div className="px-4 py-4">
          {node.breadcrumb.length > 0 && (
            <nav className="mb-2 flex flex-wrap items-center gap-1 text-[12px]" style={{ color: 'var(--text-muted)' }}>
              {node.breadcrumb.map((b) => (
                <span key={b.id} className="flex items-center gap-1">
                  <button type="button" onClick={() => onNavigate(b.id)} className="hover:underline">{b.name}</button>
                  <ChevronRight size={11} aria-hidden />
                </span>
              ))}
            </nav>
          )}

          <div className="flex flex-wrap items-start justify-between gap-3">
            <div className="min-w-0">
              <h2 className="text-[20px] font-extrabold">{node.name}</h2>
              <p className="mt-0.5 flex flex-wrap items-center gap-2 text-[12px]" style={{ color: 'var(--text-muted)' }}>
                <Badge>{node.typeName}</Badge>
                {node.environment !== 'NotApplicable' && (
                  <Badge tone={environmentTone[node.environment]}>{environmentLabel[node.environment]}</Badge>
                )}
                {node.isPaid && <Badge tone="warning">De pago</Badge>}
              </p>
            </div>

            <div className="flex flex-wrap gap-2">
              <Button onClick={() => onAddChild(node.id)}><Plus size={13} /> Agregar dentro</Button>
              <Button onClick={() => onEdit(node)}><Pencil size={13} /> Editar</Button>
              {canDelete && (
                <Button
                  variant="danger"
                  title="Inactivar el nodo"
                  loading={remove.isPending}
                  onClick={() => {
                    const hijos = tree.filter((n) => n.parentId === node.id).length
                    const mensaje = hijos > 0
                      ? `«${node.name}» tiene ${hijos} nodo(s) dentro. Se inactivarán todos junto con sus `
                        + 'credenciales. Nada se borra: puede restaurar la rama entera desde la papelera. ¿Continuar?'
                      : `¿Inactivar «${node.name}» y sus credenciales? Se conservan y puede restaurarlos `
                        + 'desde la papelera.'
                    if (confirm(mensaje)) remove.mutate(true)
                  }}
                >
                  <Trash2 size={13} />
                </Button>
              )}
            </div>
          </div>

          {error && <div className="mt-3"><ErrorNote message={error} /></div>}

          <dl className="mt-4 grid gap-x-6 gap-y-3 sm:grid-cols-2">
            {node.identifier && <Dato termino={node.identifierLabel ?? 'Identificador'} valor={<code className="font-mono text-[12px]">{node.identifier}</code>} />}
            {node.url && (
              <Dato
                termino="URL"
                valor={
                  <a href={node.url} target="_blank" rel="noreferrer" className="inline-flex items-center gap-1 hover:underline" style={{ color: 'var(--brand)' }}>
                    {node.url} <ExternalLink size={11} />
                  </a>
                }
              />
            )}
            {node.provider && <Dato termino="Proveedor" valor={node.provider} />}
            {node.region && <Dato termino="Región" valor={node.region} />}
            {node.ownerName && <Dato termino="Responsable" valor={node.ownerName} />}
            {node.isPaid && (
              <>
                <Dato termino="Costo" valor={`${formatMoney(node.cost)} · ${billingCycleLabel[node.billingCycle]}`} />
                {node.renewsAt && <Dato termino="Renueva" valor={formatDate(node.renewsAt)} />}
                {node.paymentMethod && <Dato termino="Forma de pago" valor={node.paymentMethod} />}
              </>
            )}
          </dl>

          {node.notes && (
            <p className="mt-4 whitespace-pre-wrap rounded-sm border px-3 py-2 text-[13px]" style={{ borderColor: 'var(--line)' }}>
              {node.notes}
            </p>
          )}
        </div>
      </Panel>

      <Panel
        title={`Credenciales (${node.credentials.length})`}
        action={<Button variant="primary" onClick={() => setCredentialDialog({})}><Plus size={13} /> Agregar</Button>}
      >
        {node.credentials.length === 0 ? (
          <p className="px-4 py-6 text-center text-[13px]" style={{ color: 'var(--text-muted)' }}>
            Sin credenciales guardadas en este nodo.
          </p>
        ) : (
          <ul className="divide-y" style={{ borderColor: 'var(--line)' }}>
            {node.credentials.map((c) => (
              <CredentialRow
                key={c.id}
                credential={c}
                canDelete={canDelete}
                onEdit={() => setCredentialDialog({ credential: c })}
                onDeleted={invalidate}
              />
            ))}
          </ul>
        )}
      </Panel>

      {node.children.length > 0 && (
        <Panel title={`Contiene (${node.children.length})`}>
          <div className="overflow-x-auto">
            <table className="grid-table">
              <thead><tr><th>Nombre</th><th>Tipo</th><th>Identificador</th><th>Entorno</th><th className="text-right">Credenciales</th></tr></thead>
              <tbody>
                {node.children.map((child) => (
                  <tr key={child.id}>
                    <td>
                      <button type="button" onClick={() => onNavigate(child.id)} className="flex items-center gap-2 font-semibold hover:underline">
                        <NodeIcon name={child.icon} size={13} />
                        {child.name}
                      </button>
                    </td>
                    <td>{child.typeName}</td>
                    <td className="font-mono text-[11px]">{child.identifier ?? '—'}</td>
                    <td>
                      {child.environment === 'NotApplicable'
                        ? <span style={{ color: 'var(--text-muted)' }}>—</span>
                        : <Badge tone={environmentTone[child.environment]}>{environmentLabel[child.environment]}</Badge>}
                    </td>
                    <td className="text-right tabular-nums">{child.credentialCount || '—'}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </Panel>
      )}

      {credentialDialog && (
        <CredentialDialog
          assetId={node.id}
          credential={credentialDialog.credential}
          onClose={() => setCredentialDialog(null)}
          onSaved={invalidate}
        />
      )}

      {types.length === 0 && <ErrorNote message="No hay tipos de nodo configurados." />}
    </div>
  )
}

function Dato({ termino, valor }: { termino: string; valor: React.ReactNode }) {
  return (
    <div>
      <dt><Eyebrow>{termino}</Eyebrow></dt>
      <dd className="mt-0.5 break-words text-[13px]">{valor}</dd>
    </div>
  )
}
