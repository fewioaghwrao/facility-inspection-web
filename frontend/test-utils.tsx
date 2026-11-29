import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, type RenderOptions } from "@testing-library/react";
import type { ReactElement, ReactNode } from "react";
import { NavigationGuardProvider } from "@/components/NavigationGuard";
import type { InspectionDetail, InspectionResult, Schedule } from "@/lib/api/types";

/**
 * 部品テストの共通部品（テスト専用。網羅率の対象外）。
 * TanStack Query（再試行なし）と未保存警告の Provider で包んで描画する。
 */
export function renderWithProviders(ui: ReactElement, options?: Omit<RenderOptions, "wrapper">) {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false, gcTime: Infinity }, mutations: { retry: false } },
  });
  function Wrapper({ children }: { children: ReactNode }) {
    return (
      <QueryClientProvider client={queryClient}>
        <NavigationGuardProvider>{children}</NavigationGuardProvider>
      </QueryClientProvider>
    );
  }
  return { queryClient, ...render(ui, { wrapper: Wrapper, ...options }) };
}

const emptyValue = { checkValue: null, numericValue: null, textValue: null, isAbnormal: false, comment: null, photos: [] };

/** エアコンプレッサー日常点検（デモの AIR-COMPRESSOR-DAILY と同じ4項目） */
export function airCompressorResults(): InspectionResult[] {
  return [
    { id: "r1", templateItemId: "t1", displayOrder: 0, itemName: "外観・異音", inputType: "NormalAbnormal", unit: null, minimumValue: null, maximumValue: null, isRequired: true, ...emptyValue },
    { id: "r2", templateItemId: "t2", displayOrder: 1, itemName: "吐出圧力", inputType: "Numeric", unit: "MPa", minimumValue: 0.6, maximumValue: 0.8, isRequired: true, ...emptyValue },
    { id: "r3", templateItemId: "t3", displayOrder: 2, itemName: "ドレン排出", inputType: "DoneNotDone", unit: null, minimumValue: null, maximumValue: null, isRequired: true, ...emptyValue },
    { id: "r4", templateItemId: "t4", displayOrder: 3, itemName: "特記事項", inputType: "Text", unit: null, minimumValue: null, maximumValue: null, isRequired: false, ...emptyValue },
  ];
}

export function makeDetail(overrides: Partial<InspectionDetail> = {}): InspectionDetail {
  return {
    id: "i1",
    scheduleId: "s1",
    scheduledDate: "2026-11-30",
    isScheduleCancelled: false,
    equipmentId: "e1",
    equipmentCode: "AC-001",
    equipmentName: "1号エアコンプレッサー",
    equipmentType: "AirCompressor",
    locationName: "ユーティリティ室",
    factorySiteName: "デモ第1工場",
    inspectionTemplateId: "tp1",
    templateCode: "AIR-COMPRESSOR-DAILY",
    templateName: "エアコンプレッサー日常点検",
    templateVersion: 1,
    assignedOperatorId: "o1",
    assignedOperatorName: "点検 太郎",
    performedByOperatorId: "o1",
    performedByOperatorName: "点検 太郎",
    status: "InProgress",
    revision: 2,
    startedAtUtc: "2026-11-30T00:00:00Z",
    completedAtUtc: null,
    reviewedAtUtc: null,
    returnReason: null,
    abnormalCount: 0,
    results: airCompressorResults(),
    ...overrides,
  };
}

export function makeSchedule(overrides: Partial<Schedule> = {}): Schedule {
  return {
    id: "s1",
    scheduledDate: "2026-11-30",
    equipmentId: "e1",
    equipmentCode: "AC-001",
    equipmentName: "1号エアコンプレッサー",
    equipmentType: "AirCompressor",
    locationId: "l1",
    locationName: "ユーティリティ室",
    factorySiteId: "f1",
    factorySiteName: "デモ第1工場",
    inspectionTemplateId: "tp1",
    templateCode: "AIR-COMPRESSOR-DAILY",
    templateName: "エアコンプレッサー日常点検",
    templateVersion: 1,
    assignedOperatorId: "o1",
    assignedOperatorName: "点検 太郎",
    notes: null,
    isCancelled: false,
    inspectionId: "i1",
    inspectionStatus: "NotStarted",
    inspectionRevision: 1,
    createdAtUtc: "2026-11-20T00:00:00Z",
    updatedAtUtc: null,
    ...overrides,
  };
}
