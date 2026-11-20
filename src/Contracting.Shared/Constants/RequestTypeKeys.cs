namespace Contracting.Shared.Constants
{
    /// <summary>
    /// Known request-type keys that can have a configured default department.
    /// Kept as string constants (not an enum) to match the existing "RequestType" string
    /// discriminator used across FinancialClearance / LaborAttendance / EngineerRequest.
    /// </summary>
    public static class RequestTypeKeys
    {
        public const string FinancialClearance = "FinancialClearance";
        public const string LaborAttendance = "LaborAttendance";
        public const string EngineerRequest = "EngineerRequest";
        public const string InternalRequest = "InternalRequest";
        public const string TransferRequest = "TransferRequest";

        public static readonly string[] All = { FinancialClearance, LaborAttendance, EngineerRequest, InternalRequest };

        /// <summary>
        /// Request types a configurable stage workflow can be attached to. Purchase requests
        /// (<see cref="EngineerRequest"/> / <see cref="InternalRequest"/>), movement settlements
        /// (<see cref="TransferRequest"/> / <see cref="LaborAttendance"/>) and financial claims
        /// (<see cref="FinancialClearance"/>).
        /// </summary>
        public static readonly string[] Workflowable =
        {
            EngineerRequest, InternalRequest, TransferRequest, LaborAttendance, FinancialClearance
        };

        public static bool IsWorkflowable(string? requestType)
            => requestType is not null && Workflowable.Contains(requestType, StringComparer.OrdinalIgnoreCase);
    }
}
