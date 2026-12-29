import { api } from './connection'

export async function sharedFile(file: File) {
  const reader = new FileReader()
  const data = await new Promise<string>((resolve, reject) => {
    reader.onload = () => resolve(String(reader.result).split(',')[1])
    reader.onerror = () => reject(Error('Could not read the file.'))
    reader.readAsDataURL(file)
  })
  return { name: file.name, type: file.type || 'text/plain', data }
}

export function uncertainDelivery(error: unknown) {
  return error instanceof TypeError || error instanceof DOMException ||
    (error instanceof Error && error.message.startsWith('Delivery unconfirmed'))
}

export async function deliver(fields: object, id = crypto.randomUUID() as string) {
  const body = { ...fields, request: id }
  try {
    return await api('send', body)
  } catch (e) {
    if (e instanceof TypeError || e instanceof DOMException)
      return await api('receipt', { request: id })
    throw e
  }
}
