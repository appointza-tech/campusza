import axios, { AxiosInstance, AxiosResponse } from 'axios';
import { getApiBaseUrl } from '@/utils/environment.util';
import { clearAuthSession, readAuthSession, readAuthToken, stripClosedScreen } from '@/utils/auth-session';
import { readAcademicYearId } from '@/utils/academic-year-session';

function hasText(value: unknown): boolean {
  return value != null && String(value).trim() !== "";
}

/** Every select, save, update, and delete carries the sidebar academic year when the caller did not set one. */
function stampAcademicYear(item: Record<string, unknown>, url: string): Record<string, unknown> {
  void url;
  if (item.listallyears === true || item.listAllYears === true) {
    return item;
  }
  const yearId = readAcademicYearId();
  if (!yearId) return item;

  const next = { ...item };
  const yearKeys = ["academicyear", "academicYear", "academic_year", "academicyearid", "academicYearId"];
  if (yearKeys.some((key) => hasText(next[key]))) {
    if (!hasText(next.academicyear) && !hasText(next.academicYear) && !hasText(next.academic_year)) {
      const fromId = next.academicyearid ?? next.academicYearId;
      if (hasText(fromId)) next.academicyear = String(fromId).trim();
    }
    if (!hasText(next.academicyearid) && !hasText(next.academicYearId)) {
      const fromYear = next.academicyear ?? next.academicYear ?? next.academic_year;
      if (hasText(fromYear)) next.academicyearid = String(fromYear).trim();
    }
    return next;
  }

  next.academicyear = yearId;
  next.academicyearid = yearId;
  return next;
}

const apiClient: AxiosInstance = axios.create({
  timeout: 20000,
  headers: {
    'Content-Type': 'application/json',
  },
});

function enrichActionRequestItem(item: Record<string, unknown>) {
  const session = readAuthSession();
  if (!session) return item;

  const next = { ...item };
  const emailKeyPresent = ["email", "Email"].some((key) => Object.prototype.hasOwnProperty.call(next, key));
  const actorKeys = ["actoremail", "useremail"];
  const hasActor = actorKeys.some((key) => hasText(next[key]));
  if (!emailKeyPresent && !hasActor && session.email?.trim()) {
    next.email = session.email.trim();
  }
  if (!hasActor && session.email?.trim()) {
    next.actoremail = session.email.trim();
  }

  const orgKeys = ["organizationid", "organizationId", "organization_id", "organisationid"];
  const hasOrg = orgKeys.some((k) => {
    const v = next[k];
    return v != null && String(v).trim() !== "";
  });
  if (!hasOrg && session.organizationId?.trim()) {
    next.organizationid = session.organizationId.trim();
  }

  return next;
}

// Request interceptor — SPA has no server session cookie; stamp email/org on API payloads.
apiClient.interceptors.request.use(
  (config) => {
    config.baseURL = getApiBaseUrl();
    const token = readAuthToken();
    if (token) {
      config.headers.set("Authorization", `Bearer ${token}`);
    }
    const data = config.data;
    if (data && typeof data === "object" && data !== null && "item" in data) {
      const body = data as { item?: unknown };
      if (body.item && typeof body.item === "object" && body.item !== null) {
        const enriched = enrichActionRequestItem(body.item as Record<string, unknown>);
        body.item = stampAcademicYear(enriched, config.url ?? "");
      }
    }
    return config;
  },
  (error) => Promise.reject(error)
);

// Response interceptor
let authRedirectPending = false;

apiClient.interceptors.response.use(
  (response) => response,
  (error) => {
    const status = error?.response?.status;
    if (status === 401 && readAuthSession()) {
      clearAuthSession();
      const path = stripClosedScreen(window.location.pathname + window.location.search);
      if (!authRedirectPending && !window.location.pathname.startsWith('/signin')) {
        authRedirectPending = true;
        window.location.assign(path ? `/signin?return=${encodeURIComponent(path)}` : '/signin');
      }
    }
    return Promise.reject(error);
  }
);

// Generic response wrapper to match server's ActionRes
export interface ActionRes<T> {
    item: T;
}

export interface ActionReq<T> {
    item: T;
}

export default apiClient;
