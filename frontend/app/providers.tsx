"use client";

import { MutationCache, QueryCache, QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { useState } from "react";
import { isApiError } from "@/lib/api/errors";
import { AuthProvider, ME_QUERY_KEY } from "@/features/auth/AuthProvider";

export function Providers({ children }: { children: React.ReactNode }) {
  const [client] = useState(() => {
    // セッション切れ（401）を受けたら認証状態を消し、ログイン画面へ戻す
    const onError = (error: unknown) => {
      if (isApiError(error, 401)) queryClient.setQueryData(ME_QUERY_KEY, null);
    };
    const queryClient: QueryClient = new QueryClient({
      queryCache: new QueryCache({ onError }),
      mutationCache: new MutationCache({ onError }),
      defaultOptions: {
        queries: {
          staleTime: 15_000,
          retry: (count, error) => !isApiError(error) && count < 2,
          refetchOnWindowFocus: false,
        },
      },
    });
    return queryClient;
  });

  return (
    <QueryClientProvider client={client}>
      <AuthProvider>{children}</AuthProvider>
    </QueryClientProvider>
  );
}
