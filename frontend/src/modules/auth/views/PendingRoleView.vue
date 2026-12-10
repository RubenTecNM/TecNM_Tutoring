<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { useRouter } from 'vue-router'
import { UiAlert, UiBrand, UiButton, UiCard, UiPageHeader, UiText, UiToggle } from '../../../shared/components'
import { useTheme } from '../../../shared/composables/useTheme'
import { clearSessionMarker } from '../../../shared/utils/sessionCookie'
import { logout, me } from '../api/authApi'
import { getCachedAuthUser } from '../composables/useAuthSession'
import type { UserResponse } from '../types/auth'

const router = useRouter()
const { dark } = useTheme()

const user = ref<UserResponse | null>(getCachedAuthUser())
const isSubmitting = ref(false)
const loginControlUrl = (import.meta.env.VITE_LOGIN_CONTROL_URL || '').trim()

onMounted(async () => {
  if (user.value) return
  try {
    user.value = await me()
  } catch {
    await router.replace({ name: 'login' })
  }
})

async function handleLogout(): Promise<void> {
  if (isSubmitting.value) return
  isSubmitting.value = true
  try {
    await logout()
    clearSessionMarker()
    await router.replace({ name: 'login' })
  } finally {
    isSubmitting.value = false
  }
}

async function handleReenterFromPortal(): Promise<void> {
  if (isSubmitting.value || !loginControlUrl) return
  isSubmitting.value = true
  try {
    await logout()
    clearSessionMarker()
    window.location.assign(loginControlUrl)
  } finally {
    isSubmitting.value = false
  }
}
</script>

<template>
  <div class="pending-page">
    <header class="pending-header">
      <UiBrand title="TecNM" subtitle="Campus Monclova" />
      <UiToggle v-model="dark" type="switch" label="Modo oscuro" class="theme" />
    </header>
    <main class="pending-main">
      <UiCard class="pending-card">
        <UiPageHeader
          title="Acceso pendiente de asignación de rol"
          description="Tu cuenta institucional fue registrada, pero aún no tiene un rol habilitado en el Sistema de Tutorías."
        />
        <div class="pending-body">
          <UiAlert tone="warning" role="status">
            Tu acceso está bloqueado temporalmente hasta que Coordinación de Tutorías te asigne el rol de
            <strong>Coordinador (Admin)</strong> o <strong>Docente/Tutor (User)</strong>.
          </UiAlert>

          <dl v-if="user" class="pending-user">
            <div>
              <dt>Nombre registrado</dt>
              <dd>{{ user.name }}</dd>
            </div>
            <div>
              <dt>Correo institucional</dt>
              <dd>{{ user.email }}</dd>
            </div>
            <div>
              <dt>Estado del rol</dt>
              <dd>Pendiente de asignación</dd>
            </div>
          </dl>

          <UiText variant="body" class="pending-note">
            Una vez que el administrador asigne tu rol en el sistema, cierra sesión y vuelve a ingresar desde Acceso Institucional para habilitar tus módulos.
          </UiText>

          <div class="pending-actions">
            <UiButton v-if="loginControlUrl" variant="secondary" :disabled="isSubmitting" @click="handleReenterFromPortal">
              Volver al Acceso Institucional
            </UiButton>
            <UiButton variant="primary" :disabled="isSubmitting" @click="handleLogout">
              {{ isSubmitting ? 'Cerrando sesión...' : 'Cerrar sesión' }}
            </UiButton>
          </div>
        </div>
      </UiCard>
    </main>
    <footer class="pending-footer">
      <UiText variant="body">Tecnológico Nacional de México · Campus Monclova</UiText>
    </footer>
  </div>
</template>

<style scoped>
.pending-page { min-height: 100dvh; display: flex; flex-direction: column; }
.pending-header { display: flex; align-items: center; justify-content: space-between; flex-wrap: wrap; gap: 16px; padding: 16px 32px; color: var(--color-white); background: var(--color-header-bg); border-bottom: 1px solid var(--color-border); }
.pending-header :deep(.brand) { font-size: 20px; font-weight: 700; line-height: 1.25; }
.pending-header :deep(.brand-logo) { height: 42px; filter: brightness(0) invert(1); }
.pending-header :deep(.brand small) { color: var(--color-white); font-size: 12px; font-weight: 400; margin-top: 2px; }
.pending-main { flex: 1; display: grid; place-items: center; padding: 48px 16px; }
.pending-card { width: min(100%, 540px); border-top: 4px solid var(--color-accent); }
.pending-body { display: flex; flex-direction: column; gap: 16px; margin-top: 12px; }
.pending-user { display: grid; gap: 10px; margin: 0; padding: 12px 14px; border: 1px solid var(--color-border); border-radius: 8px; background: var(--color-surface-muted, rgba(0, 0, 0, 0.02)); }
.pending-user dt { font-size: 12px; color: var(--color-text-muted); }
.pending-user dd { margin: 2px 0 0; font-weight: 600; }
.pending-note { color: var(--color-text-muted); }
.pending-actions { display: flex; flex-wrap: wrap; justify-content: flex-end; gap: 12px; }
.pending-footer { padding: 24px 16px; text-align: center; background: var(--color-footer-bg); }
.pending-footer p { margin: auto; color: var(--color-white); }
</style>
