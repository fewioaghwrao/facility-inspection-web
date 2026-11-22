"use client";

import { useRouter } from "next/navigation";
import { useEffect } from "react";
import { LoadingState } from "@/components/StateViews";
import { homePathFor, useAuth } from "@/features/auth/AuthProvider";

/** ロール別のトップへ振り分ける（WEB-COM-002） */
export default function Home() {
  const { me } = useAuth();
  const router = useRouter();

  useEffect(() => {
    if (me === null) router.replace("/login");
    else if (me) router.replace(homePathFor(me.role));
  }, [me, router]);

  return <LoadingState fullScreen />;
}
