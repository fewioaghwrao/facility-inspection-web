"use client";

import Link, { type LinkProps } from "next/link";
import { useNavigationGuard } from "./NavigationGuard";

/** 未保存の入力があるときに確認してから遷移するリンク。 */
export function GuardedLink({
  children,
  onClick,
  ...props
}: LinkProps & Omit<React.AnchorHTMLAttributes<HTMLAnchorElement>, keyof LinkProps>) {
  const { confirmLeave } = useNavigationGuard();
  return (
    <Link
      {...props}
      onClick={(e) => {
        if (!confirmLeave()) {
          e.preventDefault();
          return;
        }
        onClick?.(e);
      }}
    >
      {children}
    </Link>
  );
}
