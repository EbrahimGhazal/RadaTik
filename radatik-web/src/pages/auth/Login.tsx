import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { Link, Navigate, useLocation } from 'react-router-dom'
import { useTranslation } from 'react-i18next'
import { AuthCard, AuthLayout } from '../../components/layout/AuthLayout'
import { Button } from '../../components/ui/Button'
import { FieldLabel, Input } from '../../components/ui/Input'
import { useAuthStore } from '../../store/authStore'
import { loginWithDatabase, mapLoginUser, type SpaLoginCandidate } from '../../lib/spaAuthApi'
import { ROLE_ROUTE } from '../../types'

interface FormValues {
  userName: string
  password: string
}

export function Login() {
  const { t } = useTranslation()
  const user = useAuthStore((s) => s.user)
  const login = useAuthStore((s) => s.login)
  const location = useLocation()
  const from = (location.state as { from?: string } | null)?.from
  const [submitting, setSubmitting] = useState(false)
  const [candidates, setCandidates] = useState<SpaLoginCandidate[] | null>(null)
  const [pendingCreds, setPendingCreds] = useState<FormValues | null>(null)

  const {
    register,
    handleSubmit,
    formState: { errors },
    setError,
    getValues,
  } = useForm<FormValues>({ defaultValues: { userName: '', password: '' } })

  if (user) {
    return <Navigate to={from && from !== '/login' ? from : ROLE_ROUTE[user.role]} replace />
  }

  const applyResult = async (userName: string, password: string, selectedClientId?: number) => {
    setSubmitting(true)
    try {
      const result = await loginWithDatabase(userName, password, selectedClientId)
      if (result.ok) {
        setCandidates(null)
        setPendingCreds(null)
        login(mapLoginUser(result.user))
        return
      }
      if (result.requiresSubscriptionPick && result.candidates?.length) {
        setCandidates(result.candidates)
        setPendingCreds({ userName, password })
        setError('root', { message: result.message || t('auth.pickSubscription') })
        return
      }
      const msg = result.message
      if (msg === 'networkError') {
        setError('root', { message: t('auth.networkError') })
      } else if (msg === 'badResponse') {
        setError('root', { message: t('auth.serverError') })
      } else if (msg && msg !== 'invalidCredentials') {
        setError('root', { message: msg })
      } else {
        setError('root', { message: t('auth.invalidCredentials') })
      }
    } finally {
      setSubmitting(false)
    }
  }

  const onSubmit = async (values: FormValues) => {
    await applyResult(values.userName.trim(), values.password)
  }

  const onPickSubscription = async (clientId: number) => {
    const creds = pendingCreds ?? getValues()
    await applyResult(creds.userName.trim(), creds.password, clientId)
  }

  return (
    <AuthLayout
      heroTitle={t('auth.heroTitle')}
      heroSubtitle={t('auth.heroSubtitle')}
      footerHint={t('auth.dbLoginHint')}
    >
      <AuthCard title={t('auth.login')} subtitle={t('auth.loginSubtitle')}>
        <p className="mb-4 text-center text-xs text-rt-neutral-mid lg:hidden">{t('auth.dbLoginHint')}</p>

        {candidates && candidates.length > 0 ? (
          <div className="space-y-3">
            <p className="text-sm text-rt-neutral-mid">{t('auth.pickSubscriptionHint')}</p>
            <ul className="space-y-2">
              {candidates.map((c) => (
                <li key={c.clientId}>
                  <button
                    type="button"
                    disabled={submitting}
                    onClick={() => void onPickSubscription(c.clientId)}
                    className="w-full rounded-xl border border-rt-border bg-white px-3 py-3 text-start transition hover:border-rt-primary hover:bg-rt-primary/5 disabled:opacity-60 dark:bg-rt-surface"
                  >
                    <div className="font-medium text-rt-ink">
                      {c.displayName || c.portalUserName || c.pppoeUserName || `#${c.clientId}`}
                    </div>
                    <div className="mt-1 text-xs text-rt-neutral-mid">
                      {[c.companyName, c.networkName, c.profileName].filter(Boolean).join(' · ')}
                      {c.expiration ? ` · ${c.expiration}` : ''}
                    </div>
                    {(c.portalUserName || c.pppoeUserName) && (
                      <div className="mt-1 font-mono text-xs text-rt-neutral-mid" dir="ltr">
                        {c.portalUserName || c.pppoeUserName}
                      </div>
                    )}
                  </button>
                </li>
              ))}
            </ul>
            <Button
              type="button"
              variant="ghost"
              className="w-full"
              disabled={submitting}
              onClick={() => {
                setCandidates(null)
                setPendingCreds(null)
              }}
            >
              {t('auth.backToLogin')}
            </Button>
            {errors.root ? (
              <p className="rounded-xl bg-rt-danger/10 px-3 py-2 text-sm text-rt-danger">{errors.root.message}</p>
            ) : null}
          </div>
        ) : (
          <form className="space-y-4" onSubmit={handleSubmit(onSubmit)} noValidate>
            <div>
              <FieldLabel htmlFor="login-userName">{t('auth.userNameOrEmail')}</FieldLabel>
              <Input
                id="login-userName"
                type="text"
                autoComplete="username"
                autoCapitalize="none"
                autoCorrect="on"
                spellCheck
                inputMode="text"
                enterKeyHint="next"
                dir="ltr"
                placeholder={t('auth.userNameHint')}
                disabled={submitting}
                {...register('userName', { required: true })}
              />
              {errors.userName ? (
                <p className="mt-1.5 text-xs text-rt-danger">{t('auth.userNameOrEmail')}</p>
              ) : null}
            </div>
            <div>
              <FieldLabel htmlFor="login-password">{t('auth.password')}</FieldLabel>
              <Input
                id="login-password"
                type="password"
                autoComplete="current-password"
                autoCapitalize="none"
                spellCheck={false}
                enterKeyHint="go"
                dir="ltr"
                disabled={submitting}
                {...register('password', { required: true })}
              />
              {errors.password ? (
                <p className="mt-1.5 text-xs text-rt-danger">{t('auth.passwordRequired')}</p>
              ) : null}
            </div>
            {errors.root ? (
              <p className="rounded-xl bg-rt-danger/10 px-3 py-2 text-sm text-rt-danger">{errors.root.message}</p>
            ) : null}
            <Button type="submit" className="w-full" size="lg" disabled={submitting}>
              {submitting ? t('auth.loggingIn') : t('auth.login')}
            </Button>
          </form>
        )}

        <p className="mt-6 text-center text-sm text-rt-neutral-mid">
          <Link className="font-medium text-rt-primary transition-colors hover:underline" to="/signup">
            {t('auth.toSignup')}
          </Link>
        </p>
      </AuthCard>
    </AuthLayout>
  )
}
