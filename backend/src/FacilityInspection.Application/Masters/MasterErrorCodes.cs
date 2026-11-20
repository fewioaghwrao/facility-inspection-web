namespace FacilityInspection.Application.Masters;

public static class MasterErrorCodes
{
    public const string FactorySiteCodeExists = "factory_site_code_exists";
    public const string LocationCodeExists = "location_code_exists";
    public const string EquipmentCodeExists = "equipment_code_exists";
    public const string TemplateCodeExists = "template_code_exists";
    public const string TemplateDraftExists = "template_draft_exists";
    public const string LoginIdExists = "login_id_exists";
    public const string LastManager = "last_manager";
    public const string CannotDeactivateSelf = "cannot_deactivate_self";
    public const string OperatorHasOpenInspections = "operator_has_open_inspections";
    public const string InactiveReference = "inactive_reference";
}
