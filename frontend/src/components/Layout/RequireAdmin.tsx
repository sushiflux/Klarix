import { Outlet, Navigate } from 'react-router'
import { useAuth } from '../../context/AuthContext'
import StatusPage from '../status/StatusPage'

// The server checks the role on every call as well; this only keeps non-admins from seeing empty admin pages.
// A signed-in user without the role gets the 403 status page inside the frame (sidebar and top bar stay).
export default function RequireAdmin() {
  const { user, loading } = useAuth()
  if (loading) return null
  if (!user) return <Navigate to="/login" replace />
  if (!user.isAdmin) return <StatusPage code={403} fullscreen={false} />
  return <Outlet />
}
