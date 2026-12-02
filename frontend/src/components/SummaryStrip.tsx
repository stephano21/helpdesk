import { useState } from 'react'
import { Download } from 'lucide-react'
import { api, errorMessage } from '../lib/api'
import { Button, ErrorNote } from './ui'

export interface SummaryFigure {
  label: string
  value: string | number
  /** Destaca la cifra cuando algo exige atención: SLA incumplidos, actas anuladas. */
  tone?: 'neutral' | 'warning' | 'critical' | 'brand'
}

/**
 * Franja de cifras sobre la tabla. Se recalcula con los filtros, así que responde «de lo que estoy
 * viendo, ¿cuánto hay de cada cosa?» sin obligar a recorrer las páginas.
 *
 * La primera cifra es el total y va destacada; las demás lo desglosan.
 */
export function SummaryStrip({ figures, loading = false }: { figures: SummaryFigure[]; loading?: boolean }) {
  if (figures.length === 0) return null

  return (
    <div
      className="mb-4 grid gap-px overflow-hidden rounded-sm border"
      style={{
        borderColor: 'var(--line)',
        background: 'var(--line)',
        gridTemplateColumns: `repeat(auto-fit, minmax(120px, 1fr))`,
        opacity: loading ? 0.55 : 1,
        transition: 'opacity 120ms',
      }}
    >
      {figures.map((figure, index) => (
        <div key={figure.label} className="px-3.5 py-2.5" style={{ background: 'var(--panel)' }}>
          <p
            className="text-[19px] font-extrabold tabular-nums leading-none"
            style={{ color: colorFor(figure.tone, index === 0) }}
          >
            {typeof figure.value === 'number' ? figure.value.toLocaleString('es-EC') : figure.value}
          </p>
          <p className="eyebrow mt-1">{figure.label}</p>
        </div>
      ))}
    </div>
  )
}

function colorFor(tone: SummaryFigure['tone'], isFirst: boolean) {
  if (tone === 'critical') return 'var(--color-alert)'
  if (tone === 'warning') return 'var(--color-signal)'
  if (tone === 'brand' || isFirst) return 'var(--brand)'
  return 'var(--text)'
}

/**
 * Descarga el Excel del listado con los filtros puestos.
 *
 * La descarga no puede ser un <a href> normal: la API pide el token en la cabecera, así que se
 * baja por axios y se entrega al navegador con un enlace temporal.
 */
export function ExportButton({ endpoint, params, disabled = false }: {
  endpoint: string
  params: Record<string, string | number | boolean | undefined>
  disabled?: boolean
}) {
  const [working, setWorking] = useState(false)
  const [error, setError] = useState<string | null>(null)

  async function download() {
    setWorking(true)
    setError(null)
    try {
      const response = await api.get<Blob>(endpoint, { params, responseType: 'blob' })
      const url = URL.createObjectURL(response.data)
      const link = document.createElement('a')
      link.href = url
      link.download = fileNameFrom(response.headers['content-disposition']) ?? 'reporte.xlsx'
      document.body.appendChild(link)
      link.click()
      link.remove()
      // Sin esto el blob se queda en memoria mientras dure la pestaña.
      URL.revokeObjectURL(url)
    } catch (cause) {
      setError(errorMessage(cause, 'No se pudo generar el Excel.'))
    } finally {
      setWorking(false)
    }
  }

  return (
    <>
      <Button onClick={download} loading={working} disabled={disabled} title="Descargar en Excel lo que está viendo">
        <Download size={14} /> Exportar
      </Button>
      {error && <div className="mt-2 w-full"><ErrorNote message={error} /></div>}
    </>
  )
}

/** Lee el nombre que puso el servidor en Content-Disposition; admite el filename* de RFC 5987. */
function fileNameFrom(header: unknown): string | null {
  if (typeof header !== 'string') return null

  const utf8 = /filename\*=UTF-8''([^;]+)/i.exec(header)
  if (utf8) return decodeURIComponent(utf8[1])

  const simple = /filename="?([^";]+)"?/i.exec(header)
  return simple ? simple[1] : null
}
