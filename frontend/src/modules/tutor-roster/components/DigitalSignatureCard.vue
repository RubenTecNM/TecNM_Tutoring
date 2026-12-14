<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { UiAlert, UiBadge, UiButton, UiCard, UiText } from '../../../shared/components'
import { normalizeApiError } from '../../../shared/api/apiErrors'
import { tutorRosterApi } from '../api/tutorRosterApi'
import type { UserSignatureResponse } from '../types/tutorRoster'

defineProps<{
  roleLabel: string
}>()

const signature = ref<UserSignatureResponse | null>(null)
const isLoading = ref(false)
const isBusy = ref(false)
const errorMessage = ref('')
const successMessage = ref('')
const fileInputRef = ref<HTMLInputElement | null>(null)

const dateFormatter = new Intl.DateTimeFormat('es-MX', {
  dateStyle: 'medium',
  timeStyle: 'short',
})

async function loadSignature(): Promise<void> {
  isLoading.value = true
  errorMessage.value = ''
  try {
    signature.value = await tutorRosterApi.getOwnSignature()
  } catch (err) {
    errorMessage.value = normalizeApiError(err).message
  } finally {
    isLoading.value = false
  }
}

function triggerPicker(): void {
  fileInputRef.value?.click()
}

async function handleFileChange(event: Event): Promise<void> {
  const input = event.target as HTMLInputElement
  const file = input.files?.[0]
  input.value = ''
  if (!file || isBusy.value) return

  if (file.size > 2 * 1024 * 1024) {
    errorMessage.value = 'La imagen de firma debe pesar máximo 2 MB.'
    return
  }

  isBusy.value = true
  errorMessage.value = ''
  successMessage.value = ''
  try {
    signature.value = await tutorRosterApi.uploadOwnSignature(file)
    successMessage.value = 'Firma digital guardada correctamente. Se ajustará e insertará automáticamente en tus formatos exportados.'
  } catch (err) {
    errorMessage.value = normalizeApiError(err).message
  } finally {
    isBusy.value = false
  }
}

async function handleDelete(): Promise<void> {
  if (isBusy.value) return
  if (!window.confirm('¿Deseas eliminar tu firma digital guardada?')) return

  isBusy.value = true
  errorMessage.value = ''
  successMessage.value = ''
  try {
    await tutorRosterApi.deleteOwnSignature()
    signature.value = { hasSignature: false, contentType: null, updatedAt: null, dataUrl: null }
    successMessage.value = 'Firma digital eliminada.'
  } catch (err) {
    errorMessage.value = normalizeApiError(err).message
  } finally {
    isBusy.value = false
  }
}

onMounted(() => {
  void loadSignature()
})
</script>

<template>
  <UiCard>
    <div class="sig-head">
      <div class="sig-head-text">
        <h3 class="sig-title">Firma digital ({{ roleLabel }})</h3>
        <p class="sig-subtitle">
          Carga tu imagen de firma (PNG con fondo transparente, JPG o WEBP, máx. 2 MB) para insertarla automáticamente con proporción correcta en los documentos exportados.
        </p>
      </div>
      <div class="sig-actions">
        <input
          ref="fileInputRef"
          type="file"
          accept="image/png,image/jpeg,image/webp"
          class="sig-hidden-input"
          @change="handleFileChange"
        />
        <UiBadge :tone="signature?.hasSignature ? 'success' : 'warning'">
          {{ signature?.hasSignature ? 'Firma registrada' : 'Sin firma cargada' }}
        </UiBadge>
        <UiButton variant="primary" class="btn-sm" :loading="isBusy" :disabled="isBusy" @click="triggerPicker">
          {{ signature?.hasSignature ? 'Cambiar firma' : 'Cargar firma digital' }}
        </UiButton>
        <UiButton
          v-if="signature?.hasSignature"
          variant="secondary"
          class="btn-sm btn-danger-outline"
          :disabled="isBusy"
          @click="handleDelete"
        >
          Eliminar
        </UiButton>
      </div>
    </div>

    <UiAlert v-if="errorMessage" tone="danger" class="sig-alert">{{ errorMessage }}</UiAlert>
    <UiAlert v-if="successMessage" tone="success" class="sig-alert">{{ successMessage }}</UiAlert>

    <div v-if="isLoading && !signature" class="sig-empty">
      <UiText variant="body">Cargando firma digital...</UiText>
    </div>
    <div v-else-if="signature?.hasSignature && signature.dataUrl" class="sig-preview-box">
      <img :src="signature.dataUrl" alt="Vista previa de firma digital" class="sig-preview-img" />
      <small v-if="signature.updatedAt" class="sig-meta">
        Actualizada: {{ dateFormatter.format(new Date(signature.updatedAt)) }}
      </small>
    </div>
  </UiCard>
</template>

<style scoped>
.sig-head {
  display: flex;
  flex-wrap: wrap;
  align-items: flex-start;
  justify-content: space-between;
  gap: 0.75rem;
  width: 100%;
  min-width: 0;
}
.sig-head-text { flex: 1 1 260px; min-width: 0; }
.sig-title { margin: 0 0 0.3rem; font-size: 1.05rem; }
.sig-subtitle { margin: 0; font-size: 0.85rem; color: var(--color-text-secondary, #64748b); overflow-wrap: anywhere; }
.sig-actions { display: flex; flex-wrap: wrap; align-items: center; gap: 0.5rem; min-width: 0; max-width: 100%; }
.sig-hidden-input { display: none; }
.sig-alert { margin-top: 0.75rem; }
.sig-empty { margin-top: 0.75rem; color: var(--color-text-muted); }
.sig-preview-box {
  margin-top: 0.85rem;
  padding: 0.85rem;
  border: 1px dashed var(--color-border);
  border-radius: 8px;
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 0.4rem;
  background: #ffffff;
  max-width: 100%;
  box-sizing: border-box;
}
.sig-preview-img {
  max-width: min(100%, 260px);
  max-height: 90px;
  object-fit: contain;
}
.sig-meta {
  font-size: 0.78rem;
  color: #475569;
}
.btn-sm { padding: 0.28rem 0.65rem; font-size: 0.8rem; }
.btn-danger-outline { color: var(--color-danger-strong, #dc2626); border-color: var(--color-danger-strong, #dc2626); }
</style>
