// Public entry of the sign-in context. Split in two files so that the provider file exports only a component (fast refresh):
// authState.ts = context, types and hook, AuthProvider.tsx = the provider.
export { AuthProvider } from './AuthProvider'
export { useAuth } from './authState'
export type { User, AuthCtx } from './authState'
