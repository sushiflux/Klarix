import client from './client'

// Third-party licence list (markdown text), any signed-in user
export const getLicenses = () =>
  client.get<string>('/about/licenses', { responseType: 'text', transformResponse: [(d: string) => d] }).then(r => r.data)
