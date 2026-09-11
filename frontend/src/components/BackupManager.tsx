import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { AlertTriangle, Database, Download, Loader2, ShieldCheck, Trash2 } from 'lucide-react'
import { api, errorMessage } from '../lib/api'
import type { BackupRun, BackupStatus } from '../lib/types'
import { formatBytes, formatDateTime } from '../lib/format'
import { Badge, Button, EmptyState, ErrorNote, Loading, Panel } from './ui'

/**
 * Respaldos de la base, a pedido. El volcado se genera en el servidor y se guarda en el almacén
 * configurado; mientras corre, la lista se refresca sola hasta que termina.
 */
export function BackupManager() {
  const queryClient = useQueryClient()
  const [error, setError] = useState<string | null>(null)
  const [descargando, setDescargando] = useState<string | null>(null)

  const estado = useQuery({
    queryKey: ['backups', 'estado'],
    queryFn: async () => (await api.get<BackupStatus>('/backups/status')).data,
  })

  const lista = useQuery({
    queryKey: ['backups'],
    queryFn: async () => (await api.get<BackupRun[]>('/backups')).data,
    // Mientras hay uno corriendo se vuelve a preguntar: el trabajo ocurre fuera de la petición.
    refetchInterval: (query) =>
      query.state.data?.some((r) => r.status === 'Running') ? 2500 : false,
  })

  const generar = useMutation({
    mutationFn: async () => api.post('/backups'),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['backups'] })
      queryClient.invalidateQueries({ queryKey: ['backups', 'estado'] })
    },
    onError: (cause) => setError(errorMessage(cause, 'No se pudo iniciar el respaldo.')),
  })

  const eliminar = useMutation({
    mutationFn: async (id: string) => api.delete(`/backups/${id}`),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['backups'] }),
    onError: (cause) => setError(errorMessage(cause, 'No se pudo eliminar el respaldo.')),
  })

  /** El archivo va por la API autenticada, así que se baja a memoria y se entrega desde ahí. */
  async function descargar(run: BackupRun) {
    setError(null)
    setDescargando(run.id)
    try {
      const { data } = await api.get(`/backups/${run.id}/download`, { responseType: 'blob' })
      const url = URL.createObjectURL(data as Blob)
      const enlace = document.createElement('a')
      enlace.href = url
      enlace.download = run.fileName
      enlace.click()
      URL.revokeObjectURL(url)
    } catch (cause) {
      setError(errorMessage(cause, 'No se pudo descargar el respaldo.'))
    } finally {
      setDescargando(null)
    }
  }

  const corriendo = lista.data?.some((r) => r.status === 'Running') ?? false

  return (
    <div className="space-y-4">
      <Panel
        title="Respaldo de la base de datos"
        action={
          <Button
            variant="primary"
            loading={generar.isPending || corriendo}
            disabled={estado.data?.canBackup === false || corriendo}
            onClick={() => { setError(null); generar.mutate() }}
          >
            <Database size={14} /> {corriendo ? 'Generando…' : 'Generar respaldo'}
          </Button>
        }
      >
        <div className="px-4 py-4 text-[13px]">
          {estado.isLoading ? <Loading /> : estado.data?.canBackup === false ? (
            <ErrorNote message={`El servidor no puede respaldar: ${estado.data.tool}`} />
          ) : (
            <>
              <p>
                Genera un volcado completo de la base y lo guarda en{' '}
                <strong>{estado.data?.storage}</strong>. Incluye todas las empresas.
              </p>
              <p className="mt-2 flex items-start gap-1.5" style={{ color: 'var(--text-muted)' }}>
                <ShieldCheck size={14} className="mt-0.5 shrink-0" aria-hidden />
                <span>
                  El archivo se guarda cifrado, así que no sirve de nada a quien dé con él en el
                  almacén. Para restaurarlo hace falta la clave del sistema
                  (<code className="font-mono">ENCRYPTION_KEY</code>): guárdela aparte del respaldo.
                  Al descargarlo desde aquí se entrega ya descifrado.
                </span>
              </p>
              <p className="mt-1.5" style={{ color: 'var(--text-muted)' }}>
                Último respaldo correcto: {formatDateTime(estado.data?.lastCompletedAt)}.
              </p>
            </>
          )}

          {error && <div className="mt-3"><ErrorNote message={error} /></div>}
        </div>
      </Panel>

      <Panel title="Respaldos generados">
        {lista.isLoading ? <Loading /> : (lista.data?.length ?? 0) === 0 ? (
          <EmptyState
            title="Todavía no hay respaldos"
            description="Genere el primero con el botón de arriba. Quedará aquí con su fecha, su tamaño y quién lo pidió."
          />
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-[13px]">
              <thead>
                <tr>
                  <th>Archivo</th><th>Estado</th><th>Tablas</th><th>Tamaño</th>
                  <th>Pedido por</th><th></th>
                </tr>
              </thead>
              <tbody>
                {lista.data!.map((run) => (
                  <tr key={run.id}>
                    <td>
                      <span className="font-mono text-[12px]">{run.fileName}</span>
                      <span className="block text-[11px]" style={{ color: 'var(--text-muted)' }}>
                        {formatDateTime(run.startedAt)}
                      </span>
                    </td>
                    <td><Estado run={run} /></td>
                    <td>{run.tableCount ?? '—'}</td>
                    <td>{formatBytes(run.sizeBytes)}</td>
                    <td>{run.requestedByName ?? '—'}</td>
                    <td className="text-right">
                      <span className="flex justify-end gap-2">
                        {run.available && (
                          <Button
                            loading={descargando === run.id}
                            onClick={() => void descargar(run)}
                            title="Descargar descifrado"
                          >
                            <Download size={13} /> Descargar
                          </Button>
                        )}
                        {run.status !== 'Running' && !run.deletedAt && (
                          <Button
                            variant="danger"
                            title="Borrar el archivo del almacén"
                            loading={eliminar.isPending}
                            onClick={() => {
                              if (confirm(`¿Eliminar «${run.fileName}»? El archivo se borra del `
                                + 'almacén y no se puede recuperar.')) eliminar.mutate(run.id)
                            }}
                          >
                            <Trash2 size={13} />
                          </Button>
                        )}
                      </span>
                    </td>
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

function Estado({ run }: { run: BackupRun }) {
  if (run.status === 'Running')
    return <Badge><Loader2 size={10} className="animate-spin" /> Generando</Badge>
  if (run.status === 'Failed')
    return (
      <span className="flex flex-col gap-1">
        <Badge tone="critical" withIcon>Falló</Badge>
        {run.error && (
          <span className="text-[11px]" style={{ color: 'var(--text-muted)' }}>{run.error}</span>
        )}
      </span>
    )
  if (run.deletedAt)
    return (
      <span className="flex items-center gap-1.5">
        <Badge tone="neutral">Eliminado</Badge>
        <AlertTriangle size={12} style={{ color: 'var(--text-muted)' }} aria-hidden />
      </span>
    )
  return <Badge tone="good">Listo</Badge>
}
