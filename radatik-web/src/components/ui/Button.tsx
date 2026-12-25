import type { ButtonHTMLAttributes, ReactNode } from 'react'
import { cn } from '../../lib/cn'

type Variant = 'primary' | 'secondary' | 'ghost' | 'danger'
type Size = 'sm' | 'md' | 'lg'

const variantStyles: Record<Variant, string> = {
  primary:
    'bg-[#0F766E] text-white shadow-md hover:bg-[#0B5C56] active:scale-[0.98] dark:bg-[#0F766E] dark:text-white dark:hover:bg-[#14B8A6] dark:shadow-[var(--shadow-rt-glow)]',
  secondary:
    'border border-rt-border bg-rt-surface text-rt-neutral-text hover:bg-rt-neutral-bg active:scale-[0.98]',
  ghost: 'text-rt-neutral-text hover:bg-rt-neutral-bg active:scale-[0.98]',
  danger:
    'bg-[#B91C1C] text-white shadow-md hover:bg-[#991B1B] active:scale-[0.98] dark:bg-[#B91C1C] dark:text-white dark:hover:bg-[#DC2626]',
}

const sizeStyles: Record<Size, string> = {
  sm: 'px-3 py-1.5 text-xs gap-1.5 rounded-lg',
  md: 'px-4 py-2.5 text-sm gap-2 rounded-xl',
  lg: 'px-5 py-3 text-base gap-2.5 rounded-xl',
}

export function Button({
  variant = 'primary',
  size = 'md',
  className,
  children,
  leftIcon,
  rightIcon,
  ...props
}: ButtonHTMLAttributes<HTMLButtonElement> & {
  variant?: Variant
  size?: Size
  leftIcon?: ReactNode
  rightIcon?: ReactNode
}) {
  return (
    <button
      type="button"
      className={cn(
        'inline-flex items-center justify-center font-medium transition-all duration-200',
        'disabled:pointer-events-none disabled:opacity-50',
        variantStyles[variant],
        sizeStyles[size],
        className,
      )}
      {...props}
    >
      {leftIcon}
      {children}
      {rightIcon}
    </button>
  )
}
