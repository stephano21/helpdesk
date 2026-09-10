import type { ButtonHTMLAttributes, InputHTMLAttributes, ReactNode, TextareaHTMLAttributes } from 'react'
import { AlertTriangle, CheckCircle2, CircleAlert, Loader2, Info } from 'lucide-react'

/* ---------- Identificador estampado: la pieza que define el sistema ---------- */

export function Tag({ children, quiet = false }: { children: ReactNode; quiet?: boolean }) {
  return <span className={quiet ? 'tag tag-quiet' : 'tag'}>{children}</span>
}

export function Eyebrow({ children }: { children: ReactNode }) {
  return <p className="eyebrow">{children}</p>
}

/* ---------- Estado ---------- */

type Tone = 'neutral' | 'good' | 'warning' | 'critical' | 'brand'

const toneStyles: Record<Tone, { color: string; background: string; border: string }> = {
  neutral: { color: 'var(--text-muted)', background: 'transparent', border: 'var(--line)' },
  good: { color: 'var(--color-ok)', background: 'color-mix(in oklab, var(--color-ok) 10%, transparent)', border: 'color-mix(in oklab, var(--color-ok) 35%, transparent)' },
  warning: { color: 'var(--color-signal)', background: 'color-mix(in oklab, var(--color-signal) 12%, transparent)', border: 'color-mix(in oklab, var(--color-signal) 35%, transparent)' },
  critical: { color: 'var(--color-alert)', background: 'color-mix(in oklab, var(--color-alert) 10%, transparent)', border: 'color-mix(in oklab, var(--color-alert) 35%, transparent)' },
  brand: { color: 'var(--brand)', background: 'color-mix(in oklab, var(--brand) 10%, transparent)', border: 'color-mix(in oklab, var(--brand) 30%, transparent)' },
}

const toneIcons: Record<Tone, typeof Info | null> = {
  neutral: null,
  good: CheckCircle2,
  warning: AlertTriangle,
  critical: CircleAlert,
  brand: null,
}

/** El color nunca comunica solo: el estado siempre lleva texto y, cuando importa, un icono. */
export function Badge({ tone = 'neutral', children, withIcon = false }: { tone?: Tone; children: ReactNode; withIcon?: boolean }) {
  const style = toneStyles[tone]
  const Icon = withIcon ? toneIcons[tone] : null

  return (
    <span
      className="inline-flex items-center gap-1.5 rounded-sm border px-2 py-0.5 text-[11px] font-semibold whitespace-nowrap"
      style={{ color: style.color, background: style.background, borderColor: style.border }}
    >
      {Icon && <Icon size={12} strokeWidth={2.5} aria-hidden />}
      {children}
    </span>
  )
}

/* ---------- Acciones ---------- */

type ButtonProps = ButtonHTMLAttributes<HTMLButtonElement> & {
  variant?: 'primary' | 'secondary' | 'ghost' | 'danger'
  loading?: boolean
}

export function Button({ variant = 'secondary', loading = false, children, disabled, className = '', ...props }: ButtonProps) {
  const base = 'inline-flex items-center justify-center gap-2 rounded-sm px-3 py-2 text-[13px] font-semibold transition-colors disabled:opacity-50 disabled:cursor-not-allowed'

  const styles: Record<string, string> = {
    primary: 'text-white hover:brightness-110',
    secondary: 'border hover:bg-[color-mix(in_oklab,var(--brand)_6%,transparent)]',
    ghost: 'hover:bg-[color-mix(in_oklab,var(--brand)_8%,transparent)]',
    danger: 'border text-[var(--color-alert)] hover:bg-[color-mix(in_oklab,var(--color-alert)_8%,transparent)]',
  }

  const inline =
    variant === 'primary' ? { background: 'var(--brand)' }
    : variant === 'secondary' ? { borderColor: 'var(--line)', background: 'var(--panel)' }
    : variant === 'danger' ? { borderColor: 'color-mix(in oklab, var(--color-alert) 35%, transparent)', background: 'var(--panel)' }
    : undefined

  // className se concatena a las clases base en vez de heredarse del spread, que las borraría.
  return (
    <button className={`${base} ${styles[variant]} ${className}`} style={inline} disabled={disabled || loading} {...props}>
      {loading && <Loader2 size={14} className="animate-spin" aria-hidden />}
      {children}
    </button>
  )
}

/* ---------- Campos de formulario ---------- */

export function Field({ label, hint, error, required, children }: {
  label: string
  hint?: string
  error?: string
  required?: boolean
  children: ReactNode
}) {
  return (
    <label className="block">
      <span className="eyebrow">
        {label}
        {required && <span style={{ color: 'var(--color-alert)' }}> *</span>}
      </span>
      <div className="mt-1.5">{children}</div>
      {hint && !error && <span className="mt-1 block text-[12px]" style={{ color: 'var(--text-muted)' }}>{hint}</span>}
      {error && <span className="mt-1 block text-[12px]" style={{ color: 'var(--color-alert)' }}>{error}</span>}
    </label>
  )
}

const controlClass = 'w-full rounded-sm border px-2.5 py-2 text-[13px] outline-none transition-colors focus:border-[var(--brand)]'
const controlStyle = { borderColor: 'var(--line)', background: 'var(--panel)' }

export function Input(props: InputHTMLAttributes<HTMLInputElement>) {
  return <input {...props} className={`${controlClass} ${props.className ?? ''}`} style={{ ...controlStyle, ...props.style }} />
}

export function Textarea(props: TextareaHTMLAttributes<HTMLTextAreaElement>) {
  return <textarea {...props} className={`${controlClass} ${props.className ?? ''}`} style={{ ...controlStyle, ...props.style }} />
}

// Nota: no hay componente Select. Toda lista desplegable usa <Combobox>, que es buscable;
// un <select> nativo volvería a dejar listas de cientos de filas sin forma de filtrar.

/* ---------- Contenedores ---------- */

export function Panel({ title, action, children, className = '' }: {
  title?: string
  action?: ReactNode
  children: ReactNode
  className?: string
}) {
  return (
    <section className={`panel ${className}`}>
      {(title || action) && (
        <header className="flex items-center justify-between gap-3 border-b px-4 py-3" style={{ borderColor: 'var(--line)' }}>
          {title && <h2 className="text-[13px] font-bold tracking-tight">{title}</h2>}
          {action}
        </header>
      )}
      {children}
    </section>
  )
}

export function PageHeader({ eyebrow, title, description, actions }: {
  eyebrow?: string
  title: string
  description?: string
  actions?: ReactNode
}) {
  return (
    <header className="mb-5 flex flex-wrap items-end justify-between gap-4">
      <div>
        {eyebrow && <Eyebrow>{eyebrow}</Eyebrow>}
        <h1 className="mt-1 text-[26px] font-extrabold leading-tight">{title}</h1>
        {description && <p className="mt-1 max-w-2xl text-[13px]" style={{ color: 'var(--text-muted)' }}>{description}</p>}
      </div>
      {actions && <div className="flex flex-wrap items-center gap-2">{actions}</div>}
    </header>
  )
}

export function EmptyState({ title, description, action }: { title: string; description: string; action?: ReactNode }) {
  return (
    <div className="px-6 py-14 text-center">
      <p className="text-[15px] font-semibold">{title}</p>
      <p className="mx-auto mt-1 max-w-md text-[13px]" style={{ color: 'var(--text-muted)' }}>{description}</p>
      {action && <div className="mt-4 flex justify-center">{action}</div>}
    </div>
  )
}

export function Loading({ label = 'Cargando…' }: { label?: string }) {
  return (
    <div className="flex items-center justify-center gap-2 px-6 py-12 text-[13px]" style={{ color: 'var(--text-muted)' }}>
      <Loader2 size={16} className="animate-spin" aria-hidden />
      {label}
    </div>
  )
}

export function ErrorNote({ message }: { message: string }) {
  return (
    <p
      className="flex items-start gap-2 rounded-sm border px-3 py-2 text-[13px]"
      style={{
        color: 'var(--color-alert)',
        borderColor: 'color-mix(in oklab, var(--color-alert) 35%, transparent)',
        background: 'color-mix(in oklab, var(--color-alert) 8%, transparent)',
      }}
      role="alert"
    >
      <CircleAlert size={15} className="mt-0.5 shrink-0" aria-hidden />
      {message}
    </p>
  )
}
