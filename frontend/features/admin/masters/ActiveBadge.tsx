export function ActiveBadge({ active, inactiveLabel = "無効" }: { active: boolean; inactiveLabel?: string }) {
  return active ? (
    <span className="chip status-approved">
      <span aria-hidden>✓</span>有効
    </span>
  ) : (
    <span className="chip status-not-started">
      <span aria-hidden>－</span>
      {inactiveLabel}
    </span>
  );
}
