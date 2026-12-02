namespace Contracting.Shared.BusinessDtos.TransferRequestDto
{
    public class TransferRequestFilterDto
    {
        public int PageIndex { get; set; } = 1;
        public int PageSize { get; set; } = 10;
        public Guid? StatusId { get; set; }

        /// <summary>
        /// Limits the list to the requests a department currently holds — which, while a workflow
        /// is running, is the current stage's department. Lets a team lead ask for their own
        /// department's transfers, the way the financial-clearance list already allows.
        /// </summary>
        public Guid? DepartmentId { get; set; }

        public Guid? SourceProjectId { get; set; }
        public Guid? DestinationProjectId { get; set; }
        public Guid? RequestedById { get; set; }
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
        public string? Search { get; set; }
    }
}
