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
  return error instanceof TypeError || error instanceof DOMException || error instanceof SyntaxError ||
    (error instanceof Error && error.message.startsWith('Delivery unconfirmed'))
}

export async function deliver(fields: object, id: string = crypto.randomUUID(), signal?: AbortSignal) {
  const body = { ...fields, request: id }
  try {
    return await api('send', body, signal)
  } catch (e) {
    if (!uncertainDelivery(e) || signal?.aborted) throw e
    return api('receipt', { request: id }, AbortSignal.timeout(2000))
  }
}
