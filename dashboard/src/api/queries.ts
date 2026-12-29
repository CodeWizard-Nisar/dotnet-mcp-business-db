import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api, toQueryString } from "./client";
import type {
  AuditEntry,
  AuditFilterOptions,
  AuditQuery,
  Overview,
  PagedResult,
  PermissionMatrix,
  RotatedKey,
  User,
} from "./types";

/** How often the audit log refetches while the page is open, in seconds. */
export const AUDIT_REFRESH_SECONDS = 10;

export function useAuditLog(query: AuditQuery, autoRefresh: boolean) {
  return useQuery({
    queryKey: ["audit", query],
    queryFn: () => api.get<PagedResult<AuditEntry>>(`/audit${toQueryString({ ...query })}`),
    refetchInterval: autoRefresh ? AUDIT_REFRESH_SECONDS * 1000 : false,
    // Showing the previous page while the next one loads stops the table from collapsing to a
    // spinner on every keystroke in the filters.
    placeholderData: (previous) => previous,
  });
}

export function useAuditFilterOptions() {
  return useQuery({
    queryKey: ["audit-filters"],
    queryFn: () => api.get<AuditFilterOptions>("/audit/filters"),
    staleTime: 60_000,
  });
}

export function usePermissionMatrix() {
  return useQuery({
    queryKey: ["permissions"],
    queryFn: () => api.get<PermissionMatrix>("/permissions"),
    // The matrix only changes when the server's policy changes, which means a redeploy.
    staleTime: 5 * 60_000,
  });
}

export function useUsers() {
  return useQuery({
    queryKey: ["users"],
    queryFn: () => api.get<User[]>("/users"),
  });
}

export function useOverview(days: number) {
  return useQuery({
    queryKey: ["overview", days],
    queryFn: () => api.get<Overview>(`/overview?days=${days}`),
  });
}

export function useRotateKey() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: (userId: number) => api.post<RotatedKey>(`/users/${userId}/rotate-key`),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ["users"] }),
  });
}
