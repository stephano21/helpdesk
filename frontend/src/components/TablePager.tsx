import { useMemo, useState } from 'react'
import { ChevronLeft, ChevronRight } from 'lucide-react'
import { Button } from './ui'
import { Combobox } from './Combobox'

/** Tamaños de página ofrecidos. 200 es el tope que acepta la API. */
const TAMANOS = [25, 50, 100, 200]

interface TablePagerProps {
  /** Filas que existen en total, no las de esta página. */
  total: number
  page: number
  pageSize: number
  onPageChange: (page: number) => void
  onPageSizeChange?: (size: number) => void
  /** Cómo se nombra lo que se está contando, en plural: «equipos», «personas», «actas». */
  noun: string
  /** El mismo nombre en singular. Por omisión, el plural sin la «s» final. */
  nounSingular?: string
}

/**
 * Pie de tabla: cuántas filas hay, cuáles se están viendo y cómo moverse.
 *
 * Va siempre visible, aunque quepa todo en una página. Antes sólo aparecía con más de una página,
 * y filtrar por «Asignado» dejaba al usuario sin saber si eran 8 resultados u 80 —que es
 * justamente lo que quería saber al filtrar—.
 */
export function TablePager({
  total, page, pageSize, onPageChange, onPageSizeChange, noun, nounSingular,
}: TablePagerProps) {
  const totalPages = Math.max(1, Math.ceil(total / pageSize))
  const desde = total === 0 ? 0 : (page - 1) * pageSize + 1
  const hasta = Math.min(page * pageSize, total)

  const conteo = total === 0
    ? `Sin ${noun}`
    : total === 1
      ? `1 ${nounSingular ?? noun.replace(/s$/, '')}`
      : `${total.toLocaleString('es-EC')} ${noun}`

  return (
    <nav
      className="mt-3 flex flex-wrap items-center justify-between gap-3 text-[13px]"
      aria-label={`Paginación de ${noun}`}
    >
      <span style={{ color: 'var(--text-muted)' }} aria-live="polite">
        {conteo}
        {total > pageSize && (
          <> · mostrando {desde}–{hasta} · página {page} de {totalPages}</>
        )}
      </span>

      <div className="flex items-center gap-2">
        {onPageSizeChange && total > TAMANOS[0] && (
          <>
            <span className="text-[12px]" style={{ color: 'var(--text-muted)' }}>Filas</span>
            <Combobox
              srLabel="Filas por página"
              className="w-[84px]"
              value={String(pageSize)}
              onChange={(next) => onPageSizeChange(Number(next))}
              options={TAMANOS.map((n) => ({ value: String(n), label: String(n) }))}
            />
          </>
        )}

        <Button
          onClick={() => onPageChange(Math.max(1, page - 1))}
          disabled={page <= 1}
          aria-label="Página anterior"
        >
          <ChevronLeft size={14} /> Anterior
        </Button>
        <Button
          onClick={() => onPageChange(page + 1)}
          disabled={page >= totalPages}
          aria-label="Página siguiente"
        >
          Siguiente <ChevronRight size={14} />
        </Button>
      </div>
    </nav>
  )
}

/**
 * Paginación en el navegador para las listas que la API devuelve enteras —los catálogos, que son
 * decenas de filas y no justifican paginar en el servidor—. Devuelve el trozo visible y el estado
 * que necesita <TablePager>.
 */
export function useClientPaging<T>(items: T[] | undefined, initialSize = 25) {
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(initialSize)

  const total = items?.length ?? 0
  // Al filtrar, la página en la que se estaba puede dejar de existir; volver a la primera evita
  // la tabla vacía con el pie diciendo «página 4 de 2».
  const currentPage = Math.min(page, Math.max(1, Math.ceil(total / pageSize)))

  const visible = useMemo(
    () => (items ?? []).slice((currentPage - 1) * pageSize, currentPage * pageSize),
    [items, currentPage, pageSize],
  )

  return {
    visible,
    total,
    page: currentPage,
    pageSize,
    setPage,
    setPageSize: (size: number) => { setPageSize(size); setPage(1) },
  }
}
