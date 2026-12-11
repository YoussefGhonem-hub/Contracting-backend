using Contracting.Domain.Common;

namespace Contracting.Domain.Entities.master
{
    /// <summary>
    /// A shareholder company that operates inside a branch. The Egypt branch, for example, is run
    /// by three partners who share one set of functional departments (Planning, Purchasing, Site
    /// engineer, ...) but keep their own people and their own review desks.
    ///
    /// A partner is deliberately NOT a department. The departments in a branch are functional and
    /// shared — "Site engineer" holds people from every partner — so partner identity cannot be
    /// derived from the department tree and has to be recorded per employee
    /// (<see cref="Engineer.PartnerId"/>).
    ///
    /// Its only behavioural use today is workflow routing: a stage can be configured to send the
    /// request to a different department depending on which partner the requester belongs to
    /// (<see cref="RequestWorkflowStagePartnerRoute"/>).
    /// </summary>
    public class Partner : BaseAuditableEntity
    {
        public string? nameEn { get; set; }
        public string? nameAr { get; set; }

        /// <summary>
        /// A short human code (e.g. "P1", "ALFA") for screens and reports. Optional, and unique
        /// within the branch when supplied.
        /// </summary>
        public string? Code { get; set; }

        /// <summary>The branch this partner is a shareholder in. A partner never spans branches.</summary>
        public Guid BranchId { get; set; }
        public Branch? Branch { get; set; }

        /// <summary>
        /// Cleared instead of deleting when a partner leaves: existing requests and engineers keep
        /// pointing at it, but it stops being offered when configuring new routes or employees.
        /// </summary>
        public bool IsActive { get; set; } = true;

        public ICollection<Engineer> Engineers { get; set; } = new List<Engineer>();
    }
}
