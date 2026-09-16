import { useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { MapPin, Plus, Search } from 'lucide-react'
import { api, errorMessage } from '../lib/api'
import type { Asset, AssetCategory, AssetStatus, Location, Paged } from '../lib/types'
import { assetConditionLabel, assetStatusLabel, formatMoney } from '../lib/format'
import { Badge, Button, EmptyState, ErrorNote, Field, Input, Loading, PageHeader, Panel, Tag, Textarea } from '../components/ui'
import { Combobox, optionsFrom } from '../components/Combobox'

const statusTone: Record<AssetStatus, 'neutral' | 'good' | 'warning' | 'critical' | 'brand'> = {
  Available: 'good',
  Assigned: 'brand',
  InService: 'brand',
  InRepair: 'warning',
  Reserved: 'neutral',
  Retired: 'neutral',
  Lost: 'critical',
  Stolen: 'critical',
}

export default function AssetsPage() {
  const [params] = useSearchParams()
  const [search, setSearch] = useState('')
  const [status, setStatus] = useState<string>('')
  const [categoryId, setCategoryId] = useState<string>('')
  // Se llega aquí desde la lista de ubicaciones con «¿qué hay en esta sala?» en la cabeza.
  const [locationId, setLocationId] = useState<string>(params.get('ubicacion') ?? '')
  const [page, setPage] = useState(1)
  const [creating, setCreating] = useState(false)

  const categories = useQuery({
    queryKey: ['asset-categories'],
    queryFn: async () => (await api.get<AssetCategory[]>('/asset-categories')).data,
  })

  const locations = useQuery({
    queryKey: ['locations'],
    queryFn: async () => (await api.get<Location[]>('/locations')).data,
  })

  const assets = useQuery({
    queryKey: ['assets', search, status, categoryId, locationId, page],
    queryFn: async () =>
      (await api.get<Paged<Asset>>('/assets', {
        params: {
          search: search || undefined, status: status || undefined,
          categoryId: categoryId || undefined, locationId: locationId || undefined,
          page, pageSize: 25,
        },
      })).data,
  })

  return (
    <>
      <PageHeader
        eyebrow="Inventario"
        title="Equipos"
        description="Cada equipo con su etiqueta, su serie y quién lo tiene ahora."
        actions={<Button variant="primary" onClick={() => setCreating(true)}><Plus size={14} /> Registrar equipo</Button>}
      />

      <div className="mb-4 flex flex-wrap items-center gap-2">
        <div className="relative min-w-[220px] flex-1">
          <Search size={15} className="absolute left-2.5 top-1/2 -translate-y-1/2" style={{ color: 'var(--text-muted)' }} aria-hidden />
          <Input
            placeholder="Etiqueta, nombre, serie o marca"
            value={search}
            onChange={(e) => { setSearch(e.target.value); setPage(1) }}
            style={{ paddingLeft: 30 }}
            aria-label="Buscar equipos"
          />
        </div>

        <Combobox
          srLabel="Filtrar por estado"
          className="w-[190px]"
          value={status}
          onChange={(next) => { setStatus(next); setPage(1) }}
          options={[{ value: '', label: 'Todos los estados' }, ...optionsFrom(assetStatusLabel)]}
        />

        <Combobox
          srLabel="Filtrar por tipo de equipo"
          className="w-[190px]"
          value={categoryId}
          onChange={(next) => { setCategoryId(next); setPage(1) }}
          options={[
            { value: '', label: 'Todos los tipos' },
            ...(categories.data ?? []).map((category) => ({ value: category.id, label: category.name })),
          ]}
        />

        <Combobox
          srLabel="Filtrar por ubicación"
          className="w-[190px]"
          value={locationId}
          onChange={(next) => { setLocationId(next); setPage(1) }}
          searchPlaceholder="Sala, bodega, recepción…"
          options={[
            { value: '', label: 'Todas las ubicaciones' },
            ...(locations.data ?? []).map((location) => ({ value: location.id, label: location.name })),
          ]}
        />
      </div>

      <Panel>
        {assets.isLoading ? (
          <Loading />
        ) : !assets.data || assets.data.items.length === 0 ? (
          <EmptyState
            title="No hay equipos que coincidan"
            description="Ajuste la búsqueda o registre el primer equipo del inventario."
            action={<Button variant="primary" onClick={() => setCreating(true)}>Registrar equipo</Button>}
          />
        ) : (
          <div className="overflow-x-auto">
            <table className="grid-table">
              <thead>
                <tr>
                  <th>Etiqueta</th><th>Equipo</th><th>Tipo</th><th>Serie</th>
                  <th>Estado</th><th>Condición</th><th>En poder de</th><th className="text-right">Costo</th>
                </tr>
              </thead>
              <tbody>
                {assets.data.items.map((asset) => (
                  <tr key={asset.id}>
                    <td><Link to={`/equipos/${asset.id}`}><Tag>{asset.assetTag}</Tag></Link></td>
                    <td>
                      <Link to={`/equipos/${asset.id}`} className="font-semibold hover:underline">{asset.name}</Link>
                      {(asset.brand || asset.model) && (
                        <span className="block text-[12px]" style={{ color: 'var(--text-muted)' }}>
                          {[asset.brand, asset.model].filter(Boolean).join(' ')}
                        </span>
                      )}
                    </td>
                    <td>{asset.categoryName}</td>
                    <td>{asset.serialNumber ? <Tag quiet>{asset.serialNumber}</Tag> : <span style={{ color: 'var(--text-muted)' }}>—</span>}</td>
                    <td><Badge tone={statusTone[asset.status]}>{assetStatusLabel[asset.status]}</Badge></td>
                    <td>{assetConditionLabel[asset.condition]}</td>
                    <td>
                      {!asset.currentAssignment ? (
                        <span style={{ color: 'var(--text-muted)' }}>—</span>
                      ) : asset.currentAssignment.kind === 'Location' ? (
                        <span className="inline-flex items-center gap-1.5">
                          <MapPin size={13} aria-hidden style={{ color: 'var(--text-muted)' }} />
                          {asset.currentAssignment.locationName}
                        </span>
                      ) : (
                        <Link to={`/personas/${asset.currentAssignment.employeeId}`} className="hover:underline">
                          {asset.currentAssignment.employeeName}
                        </Link>
                      )}
                    </td>
                    <td className="text-right tabular-nums">{formatMoney(asset.purchaseCost)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Panel>

      {assets.data && assets.data.totalPages > 1 && (
        <nav className="mt-3 flex items-center justify-between text-[13px]">
          <span style={{ color: 'var(--text-muted)' }}>
            {assets.data.total} equipos · página {assets.data.page} de {assets.data.totalPages}
          </span>
          <div className="flex gap-2">
            <Button onClick={() => setPage((p) => Math.max(1, p - 1))} disabled={page <= 1}>Anterior</Button>
            <Button onClick={() => setPage((p) => p + 1)} disabled={page >= assets.data.totalPages}>Siguiente</Button>
          </div>
        </nav>
      )}

      {creating && (
        <NewAssetDialog
          categories={categories.data ?? []}
          locations={locations.data ?? []}
          onClose={() => setCreating(false)}
        />
      )}
    </>
  )
}

function NewAssetDialog({ categories, locations, onClose }: {
  categories: AssetCategory[]
  locations: Location[]
  onClose: () => void
}) {
  const queryClient = useQueryClient()
  const [form, setForm] = useState({
    name: '', categoryId: categories[0]?.id ?? '', brand: '', model: '',
    serialNumber: '', characteristics: '', storage: '', condition: 'Good', purchaseCost: '',
    purchaseDate: '', supplierName: '', invoiceNumber: '', warrantyUntil: '', locationId: '', notes: '',
  })
  const [error, setError] = useState<string | null>(null)

  const category = categories.find((c) => c.id === form.categoryId)

  const create = useMutation({
    mutationFn: async () =>
      api.post('/assets', {
        ...form,
        purchaseCost: form.purchaseCost ? Number(form.purchaseCost) : null,
        purchaseDate: form.purchaseDate || null,
        warrantyUntil: form.warrantyUntil || null,
        serialNumber: form.serialNumber || null,
        locationId: form.locationId || null,
        status: 'Available',
        currency: 'USD',
      }),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['assets'] })
      onClose()
    },
    onError: (cause) => setError(errorMessage(cause, 'No se pudo registrar el equipo.')),
  })

  return (
    <div className="fixed inset-0 z-50 flex items-start justify-center overflow-y-auto bg-black/50 p-4 py-10">
      <div className="panel w-full max-w-2xl" style={{ background: 'var(--panel)' }}>
        <header className="border-b px-5 py-4" style={{ borderColor: 'var(--line)' }}>
          <h2 className="text-[17px] font-bold">Registrar equipo</h2>
          <p className="text-[12px]" style={{ color: 'var(--text-muted)' }}>
            La etiqueta interna se asigna sola al guardar, según la empresa y el tipo. Los datos de
            serie, características y almacenamiento son los que se imprimen en el acta.
          </p>
        </header>

        <form
          className="grid gap-4 px-5 py-5 sm:grid-cols-2"
          onSubmit={(e) => { e.preventDefault(); setError(null); create.mutate() }}
        >
          <Combobox
            label="Tipo de equipo"
            required
            value={form.categoryId}
            onChange={(next) => setForm({ ...form, categoryId: next })}
            options={categories.map((c) => ({ value: c.id, label: c.name }))}
            searchPlaceholder="Laptop, monitor, teclado…"
          />

          <Field label="Nombre" required>
            <Input value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} required placeholder="Laptop Dell Latitude 5440" />
          </Field>

          <Field label="Número de serie" required={category?.requiresSerial}>
            <Input value={form.serialNumber} onChange={(e) => setForm({ ...form, serialNumber: e.target.value })} required={category?.requiresSerial} />
          </Field>

          <Field label="Marca"><Input value={form.brand} onChange={(e) => setForm({ ...form, brand: e.target.value })} /></Field>
          <Field label="Modelo"><Input value={form.model} onChange={(e) => setForm({ ...form, model: e.target.value })} /></Field>

          <Field label="Características" hint="Columna CARACTERÍSTICAS del acta.">
            <Input value={form.characteristics} onChange={(e) => setForm({ ...form, characteristics: e.target.value })} placeholder="Core i7 12va, 16 GB RAM" />
          </Field>

          <Field label="Almacenamiento" hint="Columna ALMACENAMIENTO del acta.">
            <Input value={form.storage} onChange={(e) => setForm({ ...form, storage: e.target.value })} placeholder="SSD 512 GB" />
          </Field>

          <Combobox
            label="Condición"
            value={form.condition}
            onChange={(next) => setForm({ ...form, condition: next })}
            options={optionsFrom(assetConditionLabel)}
          />

          <Combobox
            label="Ubicación"
            value={form.locationId}
            onChange={(next) => setForm({ ...form, locationId: next })}
            placeholder="Sin ubicación"
            searchPlaceholder="Sala, bodega, recepción…"
            emptyMessage="Créela en Configuración → Ubicaciones"
            options={[
              { value: '', label: 'Sin ubicación' },
              ...locations.map((location) => ({ value: location.id, label: location.name })),
            ]}
          />

          <Field label="Fecha de compra"><Input type="date" value={form.purchaseDate} onChange={(e) => setForm({ ...form, purchaseDate: e.target.value })} /></Field>
          <Field label="Costo (USD)"><Input type="number" step="0.01" min="0" value={form.purchaseCost} onChange={(e) => setForm({ ...form, purchaseCost: e.target.value })} /></Field>
          <Field label="Proveedor"><Input value={form.supplierName} onChange={(e) => setForm({ ...form, supplierName: e.target.value })} /></Field>
          <Field label="Factura"><Input value={form.invoiceNumber} onChange={(e) => setForm({ ...form, invoiceNumber: e.target.value })} /></Field>
          <Field label="Garantía hasta"><Input type="date" value={form.warrantyUntil} onChange={(e) => setForm({ ...form, warrantyUntil: e.target.value })} /></Field>

          <div className="sm:col-span-2">
            <Field label="Notas"><Textarea rows={2} value={form.notes} onChange={(e) => setForm({ ...form, notes: e.target.value })} /></Field>
          </div>

          {error && <div className="sm:col-span-2"><ErrorNote message={error} /></div>}

          <div className="flex justify-end gap-2 sm:col-span-2">
            <Button type="button" onClick={onClose}>Cancelar</Button>
            <Button type="submit" variant="primary" loading={create.isPending}>Registrar equipo</Button>
          </div>
        </form>
      </div>
    </div>
  )
}
