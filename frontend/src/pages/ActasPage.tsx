import { useState } from 'react'
import { Link } from 'react-router-dom'
import { useQuery } from '@tanstack/react-query'
import { Plus, Search } from 'lucide-react'
import { api } from '../lib/api'
import type { ActaListItem, ActaListSummary, Paged } from '../lib/types'
import { actaStatusLabel, actaTypeLabel, formatDate } from '../lib/format'
import { Badge, Button, EmptyState, Input, Loading, PageHeader, Panel, Tag } from '../components/ui'
import { Combobox, optionsFrom } from '../components/Combobox'
import { TablePager } from '../components/TablePager'
import { ExportButton, SummaryStrip } from '../components/SummaryStrip'

export default function ActasPage() {
  const [search, setSearch] = useState('')
  const [type, setType] = useState('')
  const [status, setStatus] = useState('')
  const [legacy, setLegacy] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(25)

  const filters = {
    search: search || undefined,
    type: type || undefined,
    status: status || undefined,
    legacy: legacy || undefined,
  }

  const actas = useQuery({
    queryKey: ['actas', filters, page, pageSize],
    queryFn: async () =>
      (await api.get<Paged<ActaListItem>>('/actas', { params: { ...filters, page, pageSize } })).data,
  })

  const summary = useQuery({
    queryKey: ['actas-summary', filters],
    queryFn: async () => (await api.get<ActaListSummary>('/actas/summary', { params: filters })).data,
  })

  return (
    <>
      <PageHeader
        eyebrow="Documentos"
        title="Actas"
        description="Entregas y devoluciones numeradas, con su PDF y su firma."
        actions={
          <>
            <ExportButton endpoint="/actas/export" params={filters} disabled={summary.data?.total === 0} />
            <Link to="/actas/nueva"><Button variant="primary"><Plus size={14} /> Nueva acta</Button></Link>
          </>
        }
      />

      <div className="mb-4 flex flex-wrap items-center gap-2">
        <div className="relative min-w-[220px] flex-1">
          <Search size={15} className="absolute left-2.5 top-1/2 -translate-y-1/2" style={{ color: 'var(--text-muted)' }} aria-hidden />
          <Input
            placeholder="N.º de acta o nombre"
            value={search}
            onChange={(e) => { setSearch(e.target.value); setPage(1) }}
            style={{ paddingLeft: 30 }}
            aria-label="Buscar actas"
          />
        </div>

        <Combobox
          srLabel="Filtrar por tipo de acta"
          className="w-[210px]"
          value={type}
          onChange={(next) => { setType(next); setPage(1) }}
          options={[
            { value: '', label: 'Entregas y devoluciones' },
            { value: 'Delivery', label: 'Sólo entregas' },
            { value: 'Return', label: 'Sólo devoluciones' },
          ]}
        />

        <Combobox
          srLabel="Filtrar histórico"
          className="w-[190px]"
          value={legacy}
          onChange={(next) => { setLegacy(next); setPage(1) }}
          options={[
            { value: '', label: 'Todas las actas' },
            { value: 'false', label: 'Sólo emitidas aquí' },
            { value: 'true', label: 'Sólo históricas' },
          ]}
        />

        <Combobox
          srLabel="Filtrar por estado del acta"
          className="w-[180px]"
          value={status}
          onChange={(next) => { setStatus(next); setPage(1) }}
          options={[{ value: '', label: 'Todos los estados' }, ...optionsFrom(actaStatusLabel)]}
        />
      </div>

      <SummaryStrip
        loading={summary.isFetching}
        figures={summary.data ? [
          { label: 'Actas', value: summary.data.total },
          { label: 'Entregas', value: summary.data.deliveries },
          { label: 'Devoluciones', value: summary.data.returns },
          { label: 'Firmadas', value: summary.data.signed },
          { label: 'Sin firmar', value: summary.data.pendingSignature, tone: summary.data.pendingSignature > 0 ? 'warning' : 'neutral' },
          { label: 'Anuladas', value: summary.data.voided, tone: summary.data.voided > 0 ? 'critical' : 'neutral' },
        ] : []}
      />

      <Panel>
        {actas.isLoading ? (
          <Loading />
        ) : !actas.data || actas.data.items.length === 0 ? (
          <EmptyState
            title="No hay actas que coincidan"
            description="Al entregar o recibir un equipo, el sistema numera el acta y genera su PDF."
            action={<Link to="/actas/nueva"><Button variant="primary">Emitir acta</Button></Link>}
          />
        ) : (
          <div className="overflow-x-auto">
            <table className="grid-table">
              <thead>
                <tr><th>N.º</th><th>Tipo</th><th>Emisor</th><th>Receptor</th><th>Fecha</th><th className="text-right">Equipos</th><th>Estado</th></tr>
              </thead>
              <tbody>
                {actas.data.items.map((acta) => (
                  <tr key={acta.id}>
                    <td><Link to={`/actas/${acta.id}`}><Tag>{acta.number}</Tag></Link></td>
                    <td>{actaTypeLabel[acta.type]}</td>
                    <td>{acta.emitterName}</td>
                    <td>
                      {acta.receiverName}
                      {acta.locationName && (
                        <span className="block text-[12px]" style={{ color: 'var(--text-muted)' }}>
                          por {acta.locationName}
                        </span>
                      )}
                    </td>
                    <td>{formatDate(acta.actaDate)}</td>
                    <td className="text-right tabular-nums">{acta.itemCount}</td>
                    <td>
                      <span className="flex flex-wrap items-center gap-1.5">
                        <Badge tone={acta.status === 'Signed' ? 'good' : acta.status === 'Voided' ? 'critical' : 'neutral'}>
                          {actaStatusLabel[acta.status]}
                        </Badge>
                        {acta.isLegacy && <Badge>Histórica</Badge>}
                        {acta.hasSignedScan && <span className="text-[11px]" style={{ color: 'var(--text-muted)' }}>escaneo cargado</span>}
                      </span>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Panel>

      {actas.data && (
        <TablePager
          total={actas.data.total}
          page={actas.data.page}
          pageSize={pageSize}
          onPageChange={setPage}
          onPageSizeChange={(size) => { setPageSize(size); setPage(1) }}
          noun="actas"
          nounSingular="acta"
        />
      )}
    </>
  )
}
