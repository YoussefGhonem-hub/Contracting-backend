namespace Contracting.Shared.Resources
{
    public static class SharedResourcesKeys
    {
        public const string InvalidCredentials = "InvalidCredentials";
        public const string Required = "Required";
        public const string CreateSuccess = "CreateSuccess";
        public const string EmailSendSuccess = "EmailSendSuccess";
        public const string DublicateEmail = "DublicateEmail";
        public const string Logout = "Logout";
        public const string UserNameLength = "UserNameLength";
        public const string PasswordLength = "PasswordLength";
        public const string FullNameLength = "FullNameLength";
        public const string EmailInvalid = "EmailInvalid";
        public const string EmailLength = "EmailLength";
        public const string PhoneNumberLength = "PhoneNumberLength";
        public const string PasswordRange = "PasswordRange";
        public const string RefreshTokenLength = "RefreshTokenLength";
        public const string RefreshTokenExpire = "RefreshTokenExpire";
        public const string ResonseLength = "ResonseLength";
        public const string GlobalException = "GlobalException";

        // Delete operations
        public const string DeleteSuccess = "DeleteSuccess";
        public const string DeleteFailed = "DeleteFailed";
        public const string EngineerDeleteSuccess = "EngineerDeleteSuccess";
        public const string StatusDeleteSuccess = "StatusDeleteSuccess";
        public const string ProjectDeleteSuccess = "ProjectDeleteSuccess";
        public const string PriorityDeleteSuccess = "PriorityDeleteSuccess";
        public const string DepartmentRemoveSuccess = "DepartmentRemoveSuccess";
        public const string BranchDeleteSuccess = "BranchDeleteSuccess";
        public const string RoleDeleteSuccess = "RoleDeleteSuccess";
        public const string RequestDeleteSuccess = "RequestDeleteSuccess";

        // Update operations
        public const string UpdateSuccess = "UpdateSuccess";
        public const string RoleUpdateSuccess = "RoleUpdateSuccess";
        public const string RoleCreateSuccess = "RoleCreateSuccess";

        // Not found messages
        public const string NotFound = "NotFound";
        public const string EngineerNotFound = "EngineerNotFound";
        public const string StatusNotFound = "StatusNotFound";
        public const string ProjectNotFound = "ProjectNotFound";
        public const string PriorityNotFound = "PriorityNotFound";
        public const string DepartmentNotFound = "DepartmentNotFound";
        public const string BranchNotFound = "BranchNotFound";
        public const string RoleNotFound = "RoleNotFound";
        public const string RequestNotFound = "RequestNotFound";

        // Business logic errors
        public const string RequestAlreadyActioned = "RequestAlreadyActioned";
        public const string BranchHasDepartments = "BranchHasDepartments";
        public const string Unauthorized = "Unauthorized";
        public const string RequestNoDepartment = "RequestNoDepartment";
        public const string CannotReassign = "CannotReassign";
        public const string TimeDurationMismatch = "TimeDurationMismatch";
        public const string StartDateAndDurationRequiredTogether = "StartDateAndDurationRequiredTogether";
        public const string DurationOutOfRange = "DurationOutOfRange";
        public const string ActionTakenSuccess = "ActionTakenSuccess";
        public const string RequestRejectedCannotEdit = "RequestRejectedCannotEdit";
        public const string RequestRejectedCannotAction = "RequestRejectedCannotAction";
        public const string DeliveryDateAlreadyConfirmed = "DeliveryDateAlreadyConfirmed";

        // Engineer site report
        public const string EngineerSiteReportCreateFailed = "EngineerSiteReportCreateFailed";
        public const string EngineerSiteReportNotFound = "EngineerSiteReportNotFound";

        // Survey questions
        public const string SurveyQuestionCreateFailed = "SurveyQuestionCreateFailed";
        public const string SurveyQuestionNotFound = "SurveyQuestionNotFound";

        // Authorization
        public const string SiteEngineerOnlyCreateRequest = "SiteEngineerOnlyCreateRequest";

        // Purchase Request
        public const string PurchaseRequestItemsRequired = "PurchaseRequestItemsRequired";
        public const string PurchaseRequestNotFound = "PurchaseRequestNotFound";
        public const string PurchaseRequestAlreadyClosed = "PurchaseRequestAlreadyClosed";
        public const string PurchaseRequestNotReadyForReceipt = "PurchaseRequestNotReadyForReceipt";
        public const string GoodsReceiptItemsRequired = "GoodsReceiptItemsRequired";
        public const string GoodsReceiptQuantityExceedsRequested = "GoodsReceiptQuantityExceedsRequested";
        public const string GoodsReceiptItemNotPartOfRequest = "GoodsReceiptItemNotPartOfRequest";
        public const string GoodsReceiptQuantityMustBePositive = "GoodsReceiptQuantityMustBePositive";
        public const string ConstructionItemNotFound = "ConstructionItemNotFound";
        public const string InvalidConstructionItemField = "InvalidConstructionItemField";

        // Notifications
        public const string NotificationNewRequestTitle = "NotificationNewRequestTitle";
        public const string NotificationNewRequestBody = "NotificationNewRequestBody";
        public const string NotificationRequestUpdatedTitle = "NotificationRequestUpdatedTitle";
        public const string NotificationRequestUpdatedBody = "NotificationRequestUpdatedBody";
        public const string NotificationAssignedTitle = "NotificationAssignedTitle";
        public const string NotificationAssignedBody = "NotificationAssignedBody";
        public const string NotificationAssignedUpdateTitle = "NotificationAssignedUpdateTitle";
        public const string NotificationAssignedUpdateBody = "NotificationAssignedUpdateBody";
        public const string NotificationReassignedTitle = "NotificationReassignedTitle";
        public const string NotificationReassignedBody = "NotificationReassignedBody";
        public const string NotificationMissingInfoTitle = "NotificationMissingInfoTitle";
        public const string NotificationMissingInfoBody = "NotificationMissingInfoBody";
        public const string NotificationPartialReceiptTitle = "NotificationPartialReceiptTitle";
        public const string NotificationPartialReceiptBody = "NotificationPartialReceiptBody";
        public const string NotificationReceiptConfirmedTitle = "NotificationReceiptConfirmedTitle";
        public const string NotificationReceiptConfirmedBody = "NotificationReceiptConfirmedBody";
        public const string NotificationReceiptRequiredTitle = "NotificationReceiptRequiredTitle";
        public const string NotificationReceiptRequiredBody = "NotificationReceiptRequiredBody";
        public const string NotificationTransferCompletedTitle = "NotificationTransferCompletedTitle";
        public const string NotificationTransferCompletedBody = "NotificationTransferCompletedBody";
        public const string NotificationTransferCancelledTitle = "NotificationTransferCancelledTitle";
        public const string NotificationTransferCancelledBody = "NotificationTransferCancelledBody";
        public const string NotificationFinancialClearanceNewTitle = "NotificationFinancialClearanceNewTitle";
        public const string NotificationFinancialClearanceNewBody = "NotificationFinancialClearanceNewBody";
        public const string NotificationFinancialClearanceResumedTitle = "NotificationFinancialClearanceResumedTitle";
        public const string NotificationFinancialClearanceResumedBody = "NotificationFinancialClearanceResumedBody";
        public const string NotificationFinancialClearanceAssignedTitle = "NotificationFinancialClearanceAssignedTitle";
        public const string NotificationFinancialClearanceAssignedBody = "NotificationFinancialClearanceAssignedBody";
        public const string NotificationFinancialClearanceResubmittedTitle = "NotificationFinancialClearanceResubmittedTitle";
        public const string NotificationFinancialClearanceResubmittedBody = "NotificationFinancialClearanceResubmittedBody";
        public const string NotificationFinancialClearanceApprovedTitle = "NotificationFinancialClearanceApprovedTitle";
        public const string NotificationFinancialClearanceApprovedBody = "NotificationFinancialClearanceApprovedBody";
        public const string NotificationFinancialClearanceReadyTitle = "NotificationFinancialClearanceReadyTitle";
        public const string NotificationFinancialClearanceReadyBody = "NotificationFinancialClearanceReadyBody";
        public const string NotificationFinancialClearanceClosedTitle = "NotificationFinancialClearanceClosedTitle";
        public const string NotificationFinancialClearanceClosedBody = "NotificationFinancialClearanceClosedBody";
        public const string NotificationFinancialClearanceRejectedTitle = "NotificationFinancialClearanceRejectedTitle";
        public const string NotificationFinancialClearanceRejectedBody = "NotificationFinancialClearanceRejectedBody";
        public const string NotificationFinancialClearanceMissingInfoTitle = "NotificationFinancialClearanceMissingInfoTitle";
        public const string NotificationFinancialClearanceMissingInfoBody = "NotificationFinancialClearanceMissingInfoBody";
        public const string NotificationFinancialClearanceReassignedTitle = "NotificationFinancialClearanceReassignedTitle";
        public const string NotificationFinancialClearanceReassignedBody = "NotificationFinancialClearanceReassignedBody";
        public const string NotificationLaborAttendanceNewTitle = "NotificationLaborAttendanceNewTitle";
        public const string NotificationLaborAttendanceNewBody = "NotificationLaborAttendanceNewBody";
        public const string NotificationLaborAttendanceUpdatedTitle = "NotificationLaborAttendanceUpdatedTitle";
        public const string NotificationLaborAttendanceUpdatedBody = "NotificationLaborAttendanceUpdatedBody";
        public const string NotificationLaborAttendanceAssignedTitle = "NotificationLaborAttendanceAssignedTitle";
        public const string NotificationLaborAttendanceAssignedBody = "NotificationLaborAttendanceAssignedBody";
        public const string NotificationLaborAttendanceValidatedTitle = "NotificationLaborAttendanceValidatedTitle";
        public const string NotificationLaborAttendanceValidatedBody = "NotificationLaborAttendanceValidatedBody";
        public const string NotificationLaborAttendanceReadyTitle = "NotificationLaborAttendanceReadyTitle";
        public const string NotificationLaborAttendanceReadyBody = "NotificationLaborAttendanceReadyBody";
        public const string NotificationLaborAttendanceRejectedTitle = "NotificationLaborAttendanceRejectedTitle";
        public const string NotificationLaborAttendanceRejectedBody = "NotificationLaborAttendanceRejectedBody";
        public const string NotificationLaborAttendanceMissingInfoTitle = "NotificationLaborAttendanceMissingInfoTitle";
        public const string NotificationLaborAttendanceMissingInfoBody = "NotificationLaborAttendanceMissingInfoBody";
        public const string NotificationLaborAttendanceReassignedTitle = "NotificationLaborAttendanceReassignedTitle";
        public const string NotificationLaborAttendanceReassignedBody = "NotificationLaborAttendanceReassignedBody";
        public const string NotificationTransferAssignedTitle = "NotificationTransferAssignedTitle";
        public const string NotificationTransferAssignedBody = "NotificationTransferAssignedBody";
        public const string NotificationChatAddedToGroupTitle = "NotificationChatAddedToGroupTitle";
        public const string NotificationChatAddedToGroupBody = "NotificationChatAddedToGroupBody";
        public const string NotificationChatDefaultGroupName = "NotificationChatDefaultGroupName";
        public const string NotificationChatImageSent = "NotificationChatImageSent";
        public const string NotificationVariationOrderApprovedTitle = "NotificationVariationOrderApprovedTitle";
        public const string NotificationVariationOrderApprovedBody = "NotificationVariationOrderApprovedBody";
        public const string NotificationVariationOrderRejectedTitle = "NotificationVariationOrderRejectedTitle";
        public const string NotificationVariationOrderRejectedBody = "NotificationVariationOrderRejectedBody";
        public const string MissingInfoRequiresNoteAndAttachment = "MissingInfoRequiresNoteAndAttachment";

        // Client App notifications
        public const string ClientNotificationInvoiceCreatedTitle = "ClientNotificationInvoiceCreatedTitle";
        public const string ClientNotificationInvoiceCreatedBody = "ClientNotificationInvoiceCreatedBody";
        public const string ClientNotificationInvoicePaymentUpdatedTitle = "ClientNotificationInvoicePaymentUpdatedTitle";
        public const string ClientNotificationInvoicePaymentUpdatedBody = "ClientNotificationInvoicePaymentUpdatedBody";
        public const string ClientNotificationVariationCreatedTitle = "ClientNotificationVariationCreatedTitle";
        public const string ClientNotificationVariationCreatedBody = "ClientNotificationVariationCreatedBody";
        public const string ClientNotificationMonthlyReportCreatedTitle = "ClientNotificationMonthlyReportCreatedTitle";
        public const string ClientNotificationMonthlyReportCreatedBody = "ClientNotificationMonthlyReportCreatedBody";
        public const string ClientNotificationTenderUploadedTitle = "ClientNotificationTenderUploadedTitle";
        public const string ClientNotificationTenderUploadedBody = "ClientNotificationTenderUploadedBody";
        public const string ClientNotificationScheduleUploadedTitle = "ClientNotificationScheduleUploadedTitle";
        public const string ClientNotificationScheduleUploadedBody = "ClientNotificationScheduleUploadedBody";
        public const string ClientNotificationDrawingUploadedTitle = "ClientNotificationDrawingUploadedTitle";
        public const string ClientNotificationDrawingUploadedBody = "ClientNotificationDrawingUploadedBody";

        // Validation messages - Field specific
        public const string NameEnRequired = "NameEnRequired";
        public const string NameArRequired = "NameArRequired";
        public const string NameEnMaxLength = "NameEnMaxLength";
        public const string NameArMaxLength = "NameArMaxLength";
        public const string CodeRequired = "CodeRequired";
        public const string CodeMaxLength = "CodeMaxLength";
        public const string LocationMaxLength = "LocationMaxLength";
        public const string RoleNameRequired = "RoleNameRequired";
        public const string RoleDisplayNameRequired = "RoleDisplayNameRequired";
        public const string InvalidGuid = "InvalidGuid";
        public const string OrderNumberRequired = "OrderNumberRequired";
        public const string OrderNumberGreaterThanZero = "OrderNumberGreaterThanZero";
        public const string AddressRequired = "AddressRequired";
        public const string LocationRequired = "LocationRequired";
        public const string DescriptionRequired = "DescriptionRequired";
        public const string DescriptionMaxLength = "DescriptionMaxLength";
        public const string TitleMaxLength = "TitleMaxLength";

        // Pagination validation
        public const string PageIndexMustBeGreaterThanZero = "PageIndexMustBeGreaterThanZero";
        public const string PageSizeMustBeGreaterThanZero = "PageSizeMustBeGreaterThanZero";
        public const string PageSizeMustBeLessThan100 = "PageSizeMustBeLessThan100";

    }
}
