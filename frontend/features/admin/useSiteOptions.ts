"use client";

import { useQuery } from "@tanstack/react-query";
import { equipmentApi, operatorApi, siteApi, templateApi } from "@/lib/api/endpoints";

// 選択肢用の一覧（小規模運用のため最大100件。増えたら検索付きの選択部品にする）
export function useSiteOptions(includeInactive = false) {
  return useQuery({
    queryKey: ["options", "sites", includeInactive],
    queryFn: () => siteApi.search({ pageSize: 100, includeInactive, sort: "code" }),
    staleTime: 60_000,
  });
}

export function useInspectorOptions(includeInactive = false) {
  return useQuery({
    queryKey: ["options", "inspectors", includeInactive],
    queryFn: () => operatorApi.search({ role: "Inspector", pageSize: 100, includeInactive, sort: "displayName" }),
    staleTime: 60_000,
  });
}

export function useOperatorOptions() {
  return useQuery({
    queryKey: ["options", "operators"],
    queryFn: () => operatorApi.search({ pageSize: 100, includeInactive: true, sort: "displayName" }),
    staleTime: 60_000,
  });
}

export function useInServiceEquipmentOptions() {
  return useQuery({
    queryKey: ["options", "equipments", "in-service"],
    queryFn: () => equipmentApi.search({ status: "InService", pageSize: 100, sort: "location" }),
    staleTime: 60_000,
  });
}

export function useActiveTemplateOptions() {
  return useQuery({
    queryKey: ["options", "templates", "active"],
    queryFn: () => templateApi.search({ activeOnly: true, pageSize: 100, sort: "code" }),
    staleTime: 60_000,
  });
}
