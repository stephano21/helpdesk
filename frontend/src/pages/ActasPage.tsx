import { useState } from 'react'
import { Link } from 'react-router-dom'
import { useQuery } from '@tanstack/react-query'
import { Plus, Search } from 'lucide-react'
import { api } from '../lib/api'
import type { ActaListItem, Paged } from '../lib/types'
import { actaStatusLabel, actaTypeLabel, formatDate } from '../lib/format'
import { Badge, Button, EmptyState, Input, Loading, PageHeader, Panel, Tag } from '../components/ui'
import { Combobox, optionsFrom } from '../components/Combobox'

export default function ActasPage() {
  const [search, setSearch] = useState('')
  const [type, setType] = useState('')
  const [status, setStatus] = useState('')
  const [legacy, setLegacy] = useState('')
  const [page, setPage] = useState(1)

  const actas = useQuery({
    queryKey: ['actas', search, type, status, legacy, page],
    queryFn: async () =>
      (await api.get<Paged<ActaListItem>>('/actas', {
        params: { search: search || undefined, type: type || undefined, status: status || undefined, legacy: legacy || undefined, page, pageSize: 25 },
      })).data,
  })

  return (
    <>
      <PageHeader
        eyebrow="Documentos"
        title="Actas"
        description="Entregas y devoluciones numeradas, con su PDF y su firma."
        actions={<Link to="/actas/nueva"><Button variant="primary"><Plus size={14} /> Nueva acta</Button></Link>}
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

      {actas.data && actas.data.totalPages > 1 && (
        <nav className="mt-3 flex items-center justify-between text-[13px]">
          <span style={{ color: 'var(--text-muted)' }}>
            {actas.data.total} actas · página {actas.data.page} de {actas.data.totalPages}
          </span>
          <div className="flex gap-2">
            <Button onClick={() => setPage((p) => Math.max(1, p - 1))} disabled={page <= 1}>Anterior</Button>
            <Button onClick={() => setPage((p) => p + 1)} disabled={page >= actas.data.totalPages}>Siguiente</Button>
          </div>
        </nav>
      )}
    </>
  )
}
