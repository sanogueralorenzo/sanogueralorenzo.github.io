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

export async function deliver(action: string, fields: object, id = crypto.randomUUID() as string) {
  const body = { ...fields, request: id }
  try {
    return await api(action, body)
  } catch (e) {
    if (e instanceof TypeError || e instanceof DOMException)
      return await api('receipt', { request: id })
    throw e
  }
}
