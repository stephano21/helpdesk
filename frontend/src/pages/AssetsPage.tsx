import { useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { useQuery } from '@tanstack/react-query'
import { MapPin, Pencil, Plus, Search } from 'lucide-react'
import { api } from '../lib/api'
import type { Asset, AssetCategory, AssetListSummary, AssetStatus, Location, Paged } from '../lib/types'
import { assetConditionLabel, assetStatusLabel, formatMoney } from '../lib/format'
import { Badge, Button, EmptyState, Input, Loading, PageHeader, Panel, Tag } from '../components/ui'
import { Combobox, optionsFrom } from '../components/Combobox'
import { AssetDialog } from '../components/AssetDialog'
import { EditAssetDialog } from '../components/EditAssetDialog'
import { TablePager } from '../components/TablePager'
import { ExportButton, SummaryStrip } from '../components/SummaryStrip'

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
  const [pageSize, setPageSize] = useState(25)
  const [creating, setCreating] = useState(false)
  const [editing, setEditing] = useState<Asset | null>(null)

  // Los filtros viajan juntos al listado, al resumen y a la exportación: las tres cosas tienen que
  // hablar del mismo conjunto de equipos.
  const filters = {
    search: search || undefined,
    status: status || undefined,
    categoryId: categoryId || undefined,
    locationId: locationId || undefined,
  }

  const categories = useQuery({
    queryKey: ['asset-categories'],
    queryFn: async () => (await api.get<AssetCategory[]>('/asset-categories')).data,
  })

  const locations = useQuery({
    queryKey: ['locations'],
    queryFn: async () => (await api.get<Location[]>('/locations')).data,
  })

  const assets = useQuery({
    queryKey: ['assets', filters, page, pageSize],
    queryFn: async () => (await api.get<Paged<Asset>>('/assets', { params: { ...filters, page, pageSize } })).data,
  })

  // La clave no incluye la página: cambiar de página no debe recalcular los totales.
  const summary = useQuery({
    queryKey: ['assets-summary', filters],
    queryFn: async () => (await api.get<AssetListSummary>('/assets/summary', { params: filters })).data,
  })

  return (
    <>
      <PageHeader
        eyebrow="Inventario"
        title="Equipos"
        description="Cada equipo con su etiqueta, su serie y quién lo tiene ahora."
        actions={
          <>
            <ExportButton endpoint="/assets/export" params={filters} disabled={summary.data?.total === 0} />
            <Button variant="primary" onClick={() => setCreating(true)}><Plus size={14} /> Registrar equipo</Button>
          </>
        }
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

      <SummaryStrip
        loading={summary.isFetching}
        figures={summary.data ? [
          { label: 'Equipos', value: summary.data.total },
          { label: 'Asignados', value: summary.data.assigned },
          { label: 'En servicio', value: summary.data.inService },
          { label: 'Disponibles', value: summary.data.available },
          { label: 'En reparación', value: summary.data.inRepair, tone: summary.data.inRepair > 0 ? 'warning' : 'neutral' },
          { label: 'Valor de compra', value: formatMoney(summary.data.totalValue) },
        ] : []}
      />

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
                  <th>Estado</th><th>Condición</th><th>En poder de</th><th className="text-right">Costo</th><th />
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
                    <td className="text-right">
                      <Button onClick={() => setEditing(asset)} aria-label={`Editar ${asset.assetTag}`}>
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

      {assets.data && (
        <TablePager
          total={assets.data.total}
          page={assets.data.page}
          pageSize={pageSize}
          onPageChange={setPage}
          onPageSizeChange={(size) => { setPageSize(size); setPage(1) }}
          noun="equipos"
        />
      )}

      {editing && (
        <EditAssetDialog
          asset={editing}
          categories={categories.data ?? []}
          locations={locations.data ?? []}
          onClose={() => setEditing(null)}
        />
      )}

      {creating && (
        <AssetDialog
          categories={categories.data ?? []}
          locations={locations.data ?? []}
          onClose={() => setCreating(false)}
        />
      )}
    </>
  )
}
