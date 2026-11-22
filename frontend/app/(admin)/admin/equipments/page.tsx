"use client";

import { useState } from "react";
import { PageHeader } from "@/components/PageHeader";
import { Tabs } from "@/components/Tabs";
import { EquipmentsTab } from "@/features/admin/masters/EquipmentsTab";
import { LocationsTab } from "@/features/admin/masters/LocationsTab";
import { SitesTab } from "@/features/admin/masters/SitesTab";

type Tab = "equipments" | "locations" | "sites";

/** 設備台帳（ADM-208）。設備・設置場所・工場をタブで切り替える。 */
export default function EquipmentsPage() {
  const [tab, setTab] = useState<Tab>("equipments");
  return (
    <div className="space-y-5">
      <PageHeader title="設備台帳" description="工場 → 設置場所 → 設備の順に登録します。不要になったものは削除せず、無効化（設備は停止・廃止）します。" />
      <Tabs
        label="台帳の種類"
        value={tab}
        onChange={setTab}
        tabs={[
          { value: "equipments", label: "設備" },
          { value: "locations", label: "設置場所" },
          { value: "sites", label: "工場" },
        ]}
      />
      <div role="tabpanel">
        {tab === "equipments" && <EquipmentsTab />}
        {tab === "locations" && <LocationsTab />}
        {tab === "sites" && <SitesTab />}
      </div>
    </div>
  );
}
