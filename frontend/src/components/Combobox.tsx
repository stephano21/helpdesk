import { useEffect, useId, useMemo, useRef, useState } from 'react'
import { Check, ChevronsUpDown, Search, X } from 'lucide-react'

export interface ComboboxOption {
  value: string
  label: string
  /** Segunda línea en gris: cargo, categoría, número de serie… */
  hint?: string
  /** Punto de color a la izquierda, para categorías de ticket y empresas. */
  color?: string
  disabled?: boolean
}

interface ComboboxProps {
  value: string
  onChange: (value: string) => void
  options: ComboboxOption[]
  /** Etiqueta visible. Si se omite, use `srLabel` para no dejar el control sin nombre. */
  label?: string
  /** Nombre accesible cuando no hay etiqueta visible (barras de filtros). */
  srLabel?: string
  hint?: string
  error?: string
  required?: boolean
  disabled?: boolean
  /** Texto del botón cuando no hay nada elegido y ninguna opción tiene value "". */
  placeholder?: string
  searchPlaceholder?: string
  emptyMessage?: string
  className?: string
  /** Muestra una X para volver al valor vacío sin abrir la lista. */
  clearable?: boolean
}

/**
 * Lista desplegable con búsqueda. Reemplaza al <select> nativo en todo el sistema porque
 * las listas reales —empleados, equipos, categorías— crecen hasta cientos de filas y
 * desplazarlas a ciegas es lento.
 *
 * La búsqueda ignora mayúsculas y tildes: escribir "maria cedeno" encuentra
 * "María Fernanda Cedeño", que es como la gente teclea de verdad.
 */
export function Combobox({
  value,
  onChange,
  options,
  label,
  srLabel,
  hint,
  error,
  required = false,
  disabled = false,
  placeholder = 'Seleccione…',
  searchPlaceholder = 'Buscar…',
  emptyMessage = 'Sin coincidencias',
  className = '',
  clearable = false,
}: ComboboxProps) {
  const baseId = useId()
  const listId = `${baseId}-list`
  const labelId = `${baseId}-label`

  const [open, setOpen] = useState(false)
  const [query, setQuery] = useState('')
  const [highlighted, setHighlighted] = useState(0)

  const rootRef = useRef<HTMLDivElement>(null)
  const triggerRef = useRef<HTMLButtonElement>(null)
  const searchRef = useRef<HTMLInputElement>(null)
  const listRef = useRef<HTMLUListElement>(null)

  const selected = options.find((option) => option.value === value)
  const filtered = useMemo(() => {
    const needle = normalize(query)
    if (!needle) return options
    return options.filter(
      (option) => normalize(option.label).includes(needle) || normalize(option.hint ?? '').includes(needle),
    )
  }, [options, query])

  // Al abrir, la lista arranca sobre la opción vigente para que Enter no cambie nada por accidente.
  useEffect(() => {
    if (!open) return
    const index = filtered.findIndex((option) => option.value === value)
    setHighlighted(index >= 0 ? index : 0)
    searchRef.current?.focus()
  }, [open]) // eslint-disable-line react-hooks/exhaustive-deps

  useEffect(() => {
    if (!open) return

    function onPointerDown(event: PointerEvent) {
      if (!rootRef.current?.contains(event.target as Node)) close()
    }

    document.addEventListener('pointerdown', onPointerDown)
    return () => document.removeEventListener('pointerdown', onPointerDown)
  }, [open])

  // Mantiene visible la opción resaltada al navegar con el teclado.
  useEffect(() => {
    if (!open) return
    listRef.current?.querySelector<HTMLElement>(`[data-index="${highlighted}"]`)
      ?.scrollIntoView({ block: 'nearest' })
  }, [highlighted, open])

  function close(focusTrigger = false) {
    setOpen(false)
    setQuery('')
    if (focusTrigger) triggerRef.current?.focus()
  }

  function pick(option: ComboboxOption) {
    if (option.disabled) return
    onChange(option.value)
    close(true)
  }

  function move(delta: number) {
    if (filtered.length === 0) return
    setHighlighted((current) => {
      const next = current + delta
      if (next < 0) return filtered.length - 1
      if (next >= filtered.length) return 0
      return next
    })
  }

  function onSearchKeyDown(event: React.KeyboardEvent<HTMLInputElement>) {
    switch (event.key) {
      case 'ArrowDown': event.preventDefault(); move(1); break
      case 'ArrowUp': event.preventDefault(); move(-1); break
      case 'Home': event.preventDefault(); setHighlighted(0); break
      case 'End': event.preventDefault(); setHighlighted(filtered.length - 1); break
      case 'Enter':
        event.preventDefault()
        if (filtered[highlighted]) pick(filtered[highlighted])
        break
      case 'Escape': event.preventDefault(); close(true); break
      case 'Tab': close(); break
    }
  }

  function onTriggerKeyDown(event: React.KeyboardEvent<HTMLButtonElement>) {
    if (event.key === 'ArrowDown' || event.key === 'Enter' || event.key === ' ') {
      event.preventDefault()
      setOpen(true)
      return
    }

    // Escribir una letra sobre el botón abre la lista y arranca la búsqueda con ese carácter.
    if (event.key.length === 1 && !event.metaKey && !event.ctrlKey && !event.altKey) {
      setOpen(true)
      setQuery(event.key)
    }
  }

  const describedBy = error ? `${baseId}-error` : hint ? `${baseId}-hint` : undefined

  return (
    <div className={className}>
      {label && (
        <span className="eyebrow" id={labelId}>
          {label}
          {required && <span style={{ color: 'var(--color-alert)' }}> *</span>}
        </span>
      )}

      <div ref={rootRef} className={`relative ${label ? 'mt-1.5' : ''}`}>
        <button
          ref={triggerRef}
          type="button"
          role="combobox"
          aria-expanded={open}
          aria-controls={listId}
          aria-haspopup="listbox"
          aria-labelledby={label ? labelId : undefined}
          aria-label={label ? undefined : srLabel}
          aria-describedby={describedBy}
          aria-required={required}
          disabled={disabled}
          onClick={() => (open ? close() : setOpen(true))}
          onKeyDown={onTriggerKeyDown}
          className="flex w-full items-center gap-2 rounded-sm border px-2.5 py-2 text-left text-[13px] transition-colors disabled:cursor-not-allowed disabled:opacity-50"
          style={{
            borderColor: error ? 'var(--color-alert)' : open ? 'var(--brand)' : 'var(--line)',
            background: 'var(--panel)',
          }}
        >
          {selected?.color && (
            <span className="h-2.5 w-2.5 shrink-0 rounded-full" style={{ background: selected.color }} />
          )}
          <span className="min-w-0 flex-1 truncate" style={selected ? undefined : { color: 'var(--text-muted)' }}>
            {selected?.label ?? placeholder}
          </span>

          {clearable && value !== '' && !disabled && (
            <span
              role="button"
              tabIndex={-1}
              aria-label="Quitar selección"
              onClick={(event) => { event.stopPropagation(); onChange('') }}
              className="shrink-0 rounded-sm p-0.5 hover:bg-[color-mix(in_oklab,var(--brand)_12%,transparent)]"
              style={{ color: 'var(--text-muted)' }}
            >
              <X size={13} aria-hidden />
            </span>
          )}

          <ChevronsUpDown size={14} className="shrink-0" style={{ color: 'var(--text-muted)' }} aria-hidden />
        </button>

        {open && (
          <div
            className="absolute z-50 mt-1 w-full min-w-[220px] overflow-hidden rounded-sm border shadow-lg"
            style={{ borderColor: 'var(--line)', background: 'var(--panel)' }}
          >
            <div className="flex items-center gap-2 border-b px-2.5 py-2" style={{ borderColor: 'var(--line)' }}>
              <Search size={14} className="shrink-0" style={{ color: 'var(--text-muted)' }} aria-hidden />
              <input
                ref={searchRef}
                type="text"
                value={query}
                onChange={(event) => { setQuery(event.target.value); setHighlighted(0) }}
                onKeyDown={onSearchKeyDown}
                placeholder={searchPlaceholder}
                aria-label={`Buscar en ${label ?? srLabel ?? 'la lista'}`}
                aria-controls={listId}
                aria-activedescendant={filtered[highlighted] ? `${baseId}-option-${highlighted}` : undefined}
                className="w-full bg-transparent text-[13px] outline-none"
                autoComplete="off"
                spellCheck={false}
              />
            </div>

            <ul ref={listRef} id={listId} role="listbox" aria-labelledby={label ? labelId : undefined} className="max-h-64 overflow-y-auto py-1">
              {filtered.length === 0 ? (
                <li className="px-3 py-3 text-center text-[12px]" style={{ color: 'var(--text-muted)' }}>
                  {emptyMessage}
                </li>
              ) : (
                filtered.map((option, index) => {
                  const isSelected = option.value === value
                  const isHighlighted = index === highlighted

                  return (
                    <li
                      key={option.value || `__empty-${index}`}
                      id={`${baseId}-option-${index}`}
                      data-index={index}
                      role="option"
                      aria-selected={isSelected}
                      aria-disabled={option.disabled}
                      onPointerMove={() => setHighlighted(index)}
                      onClick={() => pick(option)}
                      className="flex cursor-pointer items-center gap-2 px-2.5 py-1.5 text-[13px]"
                      style={{
                        background: isHighlighted ? 'color-mix(in oklab, var(--brand) 10%, transparent)' : 'transparent',
                        opacity: option.disabled ? 0.5 : 1,
                      }}
                    >
                      <Check
                        size={14}
                        className="shrink-0"
                        style={{ color: 'var(--brand)', visibility: isSelected ? 'visible' : 'hidden' }}
                        aria-hidden
                      />
                      {option.color && (
                        <span className="h-2.5 w-2.5 shrink-0 rounded-full" style={{ background: option.color }} />
                      )}
                      <span className="min-w-0 flex-1">
                        <span className="block truncate">{option.label}</span>
                        {option.hint && (
                          <span className="block truncate text-[11px]" style={{ color: 'var(--text-muted)' }}>
                            {option.hint}
                          </span>
                        )}
                      </span>
                    </li>
                  )
                })
              )}
            </ul>
          </div>
        )}
      </div>

      {hint && !error && (
        <span id={`${baseId}-hint`} className="mt-1 block text-[12px]" style={{ color: 'var(--text-muted)' }}>
          {hint}
        </span>
      )}
      {error && (
        <span id={`${baseId}-error`} className="mt-1 block text-[12px]" style={{ color: 'var(--color-alert)' }}>
          {error}
        </span>
      )}
    </div>
  )
}

/** Minúsculas y sin tildes, para que "cedeno" encuentre "Cedeño". */
function normalize(text: string) {
  return text.normalize('NFD').replace(/\p{Diacritic}/gu, '').toLowerCase().trim()
}

/** Atajo para construir opciones desde los diccionarios de etiquetas de `lib/format`. */
export function optionsFrom(labels: Record<string, string>): ComboboxOption[] {
  return Object.entries(labels).map(([value, label]) => ({ value, label }))
}
