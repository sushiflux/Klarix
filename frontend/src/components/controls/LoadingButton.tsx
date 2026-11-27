import type { ButtonHTMLAttributes } from 'react'

interface Props extends ButtonHTMLAttributes<HTMLButtonElement> {
  loading?: boolean
}

/**
 * Button whose loading state never changes its size: the label stays in place (invisible) and the spinner sits above it.
 * Disabled and aria-busy while loading. Use together with the usual classes (`cl-btn cl-btn-primary`).
 */
export default function LoadingButton({ loading = false, disabled, className = '', children, type = 'button', ...rest }: Props) {
  return (
    <button
      {...rest}
      type={type}
      disabled={disabled || loading}
      aria-busy={loading || undefined}
      className={`cl-loading-btn ${className}`.trim()}
      data-loading={loading || undefined}
    >
      <span className="cl-loading-btn-label">{children}</span>
      {loading && <span className="cl-loading-btn-spinner" aria-hidden />}
    </button>
  )
}
