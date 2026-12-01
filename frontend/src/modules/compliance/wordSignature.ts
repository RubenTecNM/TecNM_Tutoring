export async function readWordSignature(file: File): Promise<string> {
  if (!['image/png', 'image/jpeg', 'image/webp'].includes(file.type)) {
    throw new Error('Formato de firma inválido. Usa PNG, JPG o WEBP.')
  }
  if (file.size > 2 * 1024 * 1024) {
    throw new Error('La imagen de firma excede 2 MB.')
  }

  if (file.type !== 'image/webp') {
    return new Promise((resolve, reject) => {
      const reader = new FileReader()
      reader.onload = () => resolve(String(reader.result))
      reader.onerror = () => reject(new Error('No se pudo leer la imagen de la firma.'))
      reader.readAsDataURL(file)
    })
  }

  const url = URL.createObjectURL(file)
  try {
    const image = new Image()
    image.src = url
    await image.decode()
    const scale = Math.min(1, 680 / image.naturalWidth, 220 / image.naturalHeight)
    const canvas = document.createElement('canvas')
    canvas.width = Math.max(1, Math.round(image.naturalWidth * scale))
    canvas.height = Math.max(1, Math.round(image.naturalHeight * scale))
    const context = canvas.getContext('2d')
    if (!context) throw new Error()
    context.fillStyle = '#fff'
    context.fillRect(0, 0, canvas.width, canvas.height)
    context.drawImage(image, 0, 0, canvas.width, canvas.height)
    return canvas.toDataURL('image/jpeg', 0.9)
  } catch {
    throw new Error('No se pudo leer la firma. Intenta con una imagen PNG o JPG.')
  } finally {
    URL.revokeObjectURL(url)
  }
}
