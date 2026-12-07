<script setup lang="ts">
import { onBeforeUnmount, ref, watch } from 'vue'
import { UiAlert, UiButton, UiDialog, UiText } from '../../../shared/components'
import { normalizeApiError } from '../../../shared/api/apiErrors'
import { complianceApi } from '../api/complianceApi'
import type { DeliverablePhoto } from '../types/compliance'

const props = defineProps<{
  taskId: string
  photos: DeliverablePhoto[]
  readOnly: boolean
  busy: boolean
}>()
const pendingPhotos = defineModel<File[]>({ required: true })

const maxPhotos = 10
const maxBytes = 5 * 1024 * 1024
const mimeTypes = ['image/jpeg', 'image/png', 'image/webp']
const errorMessage = ref('')
const isLoadingPhoto = ref(false)
const isViewerOpen = ref(false)
const displayedPhoto = ref<{ name: string; url: string }>()
let disposed = false

function selectPhotos(event: Event): void {
  const input = event.target as HTMLInputElement
  const files = Array.from(input.files ?? [])
  input.value = ''
  if (files.length === 0) return

  errorMessage.value = ''
  if (props.photos.length + pendingPhotos.value.length + files.length > maxPhotos) {
    errorMessage.value = 'Puedes adjuntar hasta 10 fotografías por entrega.'
    return
  }

  for (const file of files) {
    if (!mimeTypes.includes(file.type) || file.size === 0) {
      errorMessage.value = `El archivo «${file.name}» debe ser una imagen JPG, PNG o WEBP.`
      return
    }
    if (file.size > maxBytes) {
      errorMessage.value = `La imagen «${file.name}» supera 5 MB.`
      return
    }
  }
  pendingPhotos.value = [...pendingPhotos.value, ...files]
}

function removePendingPhoto(index: number): void {
  pendingPhotos.value = pendingPhotos.value.filter((_, current) => current !== index)
  errorMessage.value = ''
}

async function openPhoto(photo: DeliverablePhoto): Promise<void> {
  if (isLoadingPhoto.value) return

  isLoadingPhoto.value = true
  errorMessage.value = ''
  try {
    const content = await complianceApi.getPhotoEvidence(props.taskId, photo.id)
    if (disposed) return
    displayedPhoto.value = { name: photo.fileName, url: URL.createObjectURL(content) }
    isViewerOpen.value = true
  } catch (error) {
    errorMessage.value = normalizeApiError(error).message
  } finally {
    isLoadingPhoto.value = false
  }
}

function releasePhoto(): void {
  if (!displayedPhoto.value) return
  URL.revokeObjectURL(displayedPhoto.value.url)
  displayedPhoto.value = undefined
}

watch(isViewerOpen, (open) => {
  if (!open) releasePhoto()
})
onBeforeUnmount(() => {
  disposed = true
  releasePhoto()
})
</script>

<template>
  <section class="photo-evidence">
    <h3>Evidencias fotográficas</h3>
    <UiText>Hasta 10 fotos JPG, PNG o WEBP de 5 MB cada una.</UiText>
    <UiAlert v-if="errorMessage" tone="danger" title="Evidencias">
      <UiText>{{ errorMessage }}</UiText>
    </UiAlert>
    <label v-if="!readOnly" class="photo-picker">
      Seleccionar fotografías
      <input
        type="file"
        accept="image/jpeg,image/png,image/webp"
        multiple
        :disabled="busy"
        @change="selectPhotos"
      />
    </label>
    <ul v-if="pendingPhotos.length">
      <li v-for="(photo, index) in pendingPhotos" :key="`${photo.name}-${index}`">
        {{ photo.name }} · Por guardar
        <UiButton variant="secondary" :disabled="busy" @click="removePendingPhoto(index)">
          Quitar
        </UiButton>
      </li>
    </ul>
    <ul v-if="photos.length">
      <li v-for="photo in photos" :key="photo.id">
        <UiButton variant="secondary" :disabled="isLoadingPhoto" @click="openPhoto(photo)">
          Ver {{ photo.fileName }}
        </UiButton>
      </li>
    </ul>
    <UiText v-if="!photos.length && !pendingPhotos.length">Aún no se han guardado fotografías.</UiText>
    <UiDialog v-model="isViewerOpen" :title="displayedPhoto?.name ?? 'Evidencia fotográfica'">
      <img v-if="displayedPhoto" :src="displayedPhoto.url" :alt="displayedPhoto.name" class="evidence-image" />
      <UiButton variant="secondary" @click="isViewerOpen = false">Cerrar</UiButton>
    </UiDialog>
  </section>
</template>

<style scoped>
.photo-evidence {
  border-top: 1px solid var(--color-border, #d5dde6);
  margin-top: 0.5rem;
  padding-top: 0.75rem;
}

.photo-picker {
  display: flex;
  flex-wrap: wrap;
  gap: 0.5rem;
}

.photo-evidence li {
  margin-block: 0.35rem;
}

.evidence-image {
  display: block;
  max-width: 100%;
  max-height: 65vh;
  object-fit: contain;
  margin-bottom: 0.75rem;
}
</style>
