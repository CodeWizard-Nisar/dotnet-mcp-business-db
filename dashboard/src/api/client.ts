const KEY_STORAGE = "erpmcp.adminKey";

/**
 * The admin key lives in session storage, not local storage: closing the tab ends it. It is a
 * credential typed by a person to look at an audit trail, so it should not outlive the sitting.
 */
export const adminKey = {
  read: () => sessionStorage.getItem(KEY_STORAGE) ?? "",
  write: (key: string) => sessionStorage.setItem(KEY_STORAGE, key.trim()),
  clear: () => sessionStorage.removeItem(KEY_STORAGE),
};

/** Thrown for any non-2xx reply, carrying the status so callers can tell 403 from 500. */
export class ApiError extends Error {
  readonly status: number;

  constructor(status: number, message: string) {
    super(message);
    this.name = "ApiError";
    this.status = status;
  }
}

const baseUrl = import.meta.env.VITE_ERP_API_URL ?? "";

async function request<T>(path: string, init?: RequestInit): Promise<T> {
  const key = adminKey.read();

  if (!key) {
    throw new ApiError(401, "Enter an admin API key to load this page.");
  }

  const response = await fetch(`${baseUrl}/api/admin${path}`, {
    ...init,
    headers: { "X-Api-Key": key, ...init?.headers },
  });

  if (!response.ok) {
    throw new ApiError(response.status, await describeFailure(response));
  }

  return (await response.json()) as T;
}

/**
 * Turns a failed response into something a person can act on. The server's own message is used
 * where it sent one, because it is more specific than anything that can be guessed from a code.
 */
async function describeFailure(response: Response): Promise<string> {
  if (response.status === 401) {
    return "That API key was not accepted. Check it and try again.";
  }

  if (response.status === 403) {
    return "That key works, but it is not an admin key. The console needs one to read the audit log.";
  }

  const body = await response.text().catch(() => "");

  try {
    const problem = JSON.parse(body) as { title?: string; message?: string; errors?: Record<string, string[]> };
    const firstValidation = problem.errors ? Object.values(problem.errors).flat()[0] : undefined;
    const described = firstValidation ?? problem.message ?? problem.title;

    if (described) {
      return described;
    }
  } catch {
    // Not a problem document; fall through to the generic message below.
  }

  return `The server answered ${response.status}.`;
}

export const api = {
  get: <T>(path: string) => request<T>(path),
  post: <T>(path: string) => request<T>(path, { method: "POST" }),
};

/** Builds a query string, leaving out anything blank so the URL shows only real filters. */
export function toQueryString(params: Record<string, string | number | undefined>): string {
  const search = new URLSearchParams();

  for (const [name, value] of Object.entries(params)) {
    if (value !== undefined && value !== "") {
      search.set(name, String(value));
    }
  }

  const query = search.toString();
  return query ? `?${query}` : "";
}
