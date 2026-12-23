import { type ReactNode } from "react";
import { Navigate, Outlet, useLocation } from "react-router-dom";
import type { UserRole } from "@/config/navigation";
import {
  canAccessPath,
  getDefaultHomePath,
  isSuperAdminFromStorage,
  mustChooseSecret,
  normalizeSessionRole,
  readAuthSessionOrClear,
  sessionMatchesRoles,
  stripClosedScreen,
} from "@/utils/auth-session";

type RequireAuthProps = {
  allowedRoles: UserRole[];
};

/**
 * Platform super admin may only use `/admin/platform` (school admin screens hidden).
 */
export function AdminSchoolRouteGuard() {
  const location = useLocation();
  if (!isSuperAdminFromStorage()) {
    return <Outlet />;
  }
  const path = location.pathname.split("?")[0];
  if (path === "/admin/platform") {
    return <Outlet />;
  }
  return <Navigate to="/admin/platform" replace />;
}

/**
 * Blocks child routes when there is no `campusza_user` session.
 * Wrong role → home for that role; missing session → `/signin` with return URL.
 */
export function RequireAuth({ allowedRoles }: RequireAuthProps) {
  const location = useLocation();
  const session = readAuthSessionOrClear();
  const returnTo = stripClosedScreen(location.pathname + location.search);

  if (!session) {
    return <Navigate to="/signin" replace state={returnTo ? { from: returnTo } : undefined} />;
  }

  if (mustChooseSecret()) {
    return <Navigate to="/auth/choose-secret" replace />;
  }

  if (!sessionMatchesRoles(session.role, allowedRoles)) {
    return <Navigate to={getDefaultHomePath(session.role)} replace />;
  }

  return <Outlet />;
}

/** Settings stays owner-admin only; admin_staff is sent back to the dashboard. */
export function AdminSettingsRouteGuard() {
  const session = readAuthSessionOrClear();
  if (session && normalizeSessionRole(session.role) !== "admin") {
    return <Navigate to="/admin" replace />;
  }
  return <Outlet />;
}

/** If already signed in, send user into the app instead of showing login again. */
export function GuestOnly({ children }: { children: ReactNode }) {
  const location = useLocation();
  const session = readAuthSessionOrClear();
  const from = stripClosedScreen((location.state as { from?: string } | null)?.from);

  if (session) {
    if (mustChooseSecret()) {
      return <Navigate to="/auth/choose-secret" replace />;
    }
    const target =
      from && canAccessPath(from, session.role) ? from : getDefaultHomePath(session.role);
    return <Navigate to={target} replace />;
  }

  return children;
}
