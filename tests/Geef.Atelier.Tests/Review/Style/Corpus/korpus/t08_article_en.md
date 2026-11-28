## From Monolith to Services: What a Real Migration Teaches Beyond the Architecture Diagram

Migrating from a monolith to services is often presented as a clean architectural journey: identify boundaries, extract components, improve deployment pipelines, and enjoy the benefits of independent delivery. The reality is rarely that simple. A migration changes not only how software is structured, but also how teams communicate, how data is managed, how incidents are handled, and how success is measured.

One company’s migration, running from March 2025 to June 2026, illustrates both the promise and the difficulty of this transition. With a team of 14 engineers, the company moved to 11 services. Deploy frequency rose from 2 to 23 per week, suggesting a substantial improvement in delivery capability. Yet the path was not a straight line. Incident count initially rose from 4 to 9 per month before falling to 3. There was one rollback in October 2025, and lead engineer Sam Ortiz summarized a central challenge succinctly: "We underestimated the data migration by a factor of three."

The broad lesson is not that every organization should adopt services. It is that architectural change must be treated as an organizational, operational, and data-management challenge. The destination matters, but the journey matters too. Teams that understand this are better positioned to move quickly without losing control, to distribute systems without distributing confusion, and to turn technical change into sustainable delivery improvement.

## Start With the Problem, Not the Target Architecture

A service migration should begin with a clear explanation of the problem it is intended to solve. “The monolith is old” is not, by itself, a sufficient reason. Neither is the desire to use a fashionable architecture. A monolith can be difficult to change, difficult to deploy, or difficult to scale, but those difficulties need to be understood before they can be addressed.

The strongest justification for this migration lies in the delivery outcome. Deploy frequency rose from 2 to 23 per week. That is a meaningful change because it indicates that software could be released far more often. Frequent deployment can reduce the amount of change waiting to be released, make feedback more timely, and turn deployment into a routine activity rather than an exceptional event.

However, deployment frequency is not a universal measure of architectural quality. A team can deploy frequently while creating fragile systems, and a team can deploy less often while meeting its users’ needs effectively. The useful question is not merely whether services were created, but whether the organization became better at delivering reliable change.

This distinction prevents the migration from becoming an exercise in counting repositories or drawing increasingly elaborate diagrams. The goal is not to produce 11 services as an architectural trophy. The goal is to establish boundaries and operating practices that support the business. Architecture is a means to an end, not the end itself.

The practical takeaway is simple: define the delivery and reliability problems before defining the target system. Otherwise, a migration risks replacing visible complexity with hidden complexity.

## Service Boundaries Are Decisions About Change

Splitting a monolith requires more than separating code into smaller units. A service boundary is a decision about what should change together, what should be able to change independently, and where coordination is acceptable.

Poor boundaries can preserve the disadvantages of a monolith while adding network calls, operational overhead, and harder debugging. If several services must always be changed and released together, their physical separation may offer little practical independence. If a simple business operation requires a long chain of interactions, the system may become harder to understand even though each individual component appears smaller.

Good boundaries should therefore be evaluated through everyday work. Can engineers understand the responsibility of a service? Can they make a routine change without negotiating a broad sequence of coordinated updates? Can a failure be located without reconstructing the entire system from memory? These questions are more useful than asking whether every service is sufficiently small.

The move to 11 services should be read in that light. The number itself says little about whether the boundaries were correct. Its significance depends on whether those services supported clearer ownership and more independent delivery. The increase in deploy frequency suggests that the new structure helped unlock delivery, but the temporary rise in incidents shows that separation also introduced new risks.

The lesson is to optimize for comprehensibility and changeability rather than visual elegance. A boundary that looks neat on a diagram may be awkward in production. Conversely, a boundary that appears conservative may be exactly what the team needs while it builds operational confidence.

Service design is iterative. Teams learn where coupling hurts, where ownership is ambiguous, and where data dependencies undermine independence. Boundaries should be revisited when evidence shows that they are creating coordination rather than removing it.

## Data Migration Deserves Its Own Center of Gravity

Sam Ortiz’s statement—"We underestimated the data migration by a factor of three."—captures one of the most important lessons in the entire transition. Application code is often the visible part of a migration, while data is the part that carries historical assumptions, hidden dependencies, and irreversible consequences.

Moving functionality into services is not simply a matter of pointing new code at an existing store. Teams must understand who reads the data, who writes it, which processes depend on its timing, and what happens when old and new paths disagree. Data has gravity. It attracts integrations, reports, operational habits, and implicit expectations. Moving the code without addressing that gravity can leave the system tightly coupled.

Underestimation is especially easy when data migration is treated as a final execution step rather than a continuous design concern. The work includes validation, reconciliation, compatibility, and recovery. It also includes deciding how confidence will be established before old paths are retired.

A useful mindset is to assume that data behavior will reveal surprises that code inspection did not. Edge cases may exist in production that are absent from documentation. Consumers may rely on behavior that was never intended to be a contract. Small inconsistencies can become significant when they cross service boundaries.

The practical response is to make data migration observable and reversible wherever possible. Teams should know what has moved, what has not moved, how discrepancies are detected, and what action follows when validation fails. They should also resist the temptation to declare success merely because a transfer completed. Completion is an event; correctness is an ongoing obligation.

The quote from Ortiz should therefore not be read as a confession of poor planning alone. It is a reminder that data work routinely exceeds initial expectations because it exposes the difference between how a system is described and how it actually behaves.

## Delivery Improvement Depends on Operational Readiness

The rise from 2 to 23 deployments per week is a strong result, but it should not be separated from the incident trend. Incident count first rose from 4 to 9 per month before falling to 3. This sequence is more instructive than a simple success story.

The initial increase suggests that greater delivery activity and architectural change can introduce instability before operational practices catch up. Services create new places where failures can occur. Calls can fail between components, ownership can become unclear during an incident, and local changes can have distant effects. The system may be easier to deploy before it is easier to operate.

This is why deployment automation alone is not enough. Teams need visibility into behavior, clear ownership, and a shared approach to responding when something goes wrong. They need to distinguish a failed deployment from a failed assumption, and a local symptom from a system-wide cause.

The eventual decline to 3 incidents per month is important because it shows that the early increase was not necessarily the permanent cost of services. Reliability improved after the disruption. A migration can include a learning period in which weaknesses become visible before they are addressed.

That does not mean rising incidents should be accepted casually. Reliability is not a tax that users must pay so engineers can modernize. It means the trend should be interpreted honestly. A team that reports only the deployment improvement would tell an incomplete story. A team that looks only at the temporary incident increase might miss the eventual improvement.

The balanced lesson is that speed and stability must be managed together. Faster delivery creates value when the organization can detect problems, contain them, and learn from them. Shipping more often is helpful; shipping with confidence is better.

## A Rollback Is a Test of the Delivery System

The migration included one rollback in October 2025. In a superficial account, a rollback might appear as evidence that something went wrong. In a more useful account, it is evidence that recovery mattered.

A rollback is not merely the reversal of a technical change. It tests whether a team understands what was released, whether the previous state remains available, and whether decision-making is clear under pressure. It can expose gaps in compatibility, observability, and ownership. It can also demonstrate that the team is willing to restore service rather than defend a release.

The important cultural response is to avoid treating rollback as humiliation. If engineers fear blame, they may delay recovery or conceal uncertainty. That makes incidents harder to manage and learning less likely. A healthy organization asks what the rollback revealed and what should change as a result.

This lesson becomes more significant as deploy frequency rises. Frequent releases are most valuable when change is routine and recovery is credible. Otherwise, speed can increase anxiety rather than reduce it. Engineers may be able to deploy at any time while remaining reluctant to do so.

The rollback in October 2025 should therefore be placed alongside the other results, not hidden beneath them. It belongs to the same story as the incident curve and the data migration underestimate: delivery improved, but improvement required operational learning.

A reliable delivery system is not one in which nothing ever needs to be reversed. It is one in which teams can respond decisively, protect users, and convert failure into better practice.

## Ownership Must Extend Beyond the Codebase

Services are often associated with autonomy, but autonomy without ownership can create fragmentation. Once functionality is distributed, someone must remain responsible for behavior across boundaries.

Ownership includes more than reviewing changes. It includes understanding the service’s purpose, watching its health, responding to problems, maintaining its interfaces, and participating in decisions that affect its consumers. If ownership stops at deployment, the organization may produce services that are individually maintained but collectively neglected.

For a team of 14 engineers, this point is particularly important. The migration created 11 services, but the team still had a finite amount of attention. Operational responsibility does not multiply engineering capacity. Every additional service can bring work that is easy to underestimate: understanding failures, maintaining delivery paths, coordinating dependencies, and preserving knowledge.

This does not imply that the service count was wrong. It means that service count should never be detached from the team’s ability to operate the result. A system should fit the people responsible for it. If engineers must constantly reconstruct context or negotiate unclear responsibilities, the architecture can consume the time it was intended to save.

Clear ownership also supports better incidents. When something fails, responders should know who understands the component, who can authorize action, and how cross-service effects will be investigated. Ambiguity adds delay precisely when delay is most costly.

The broader lesson is that organizational design and system design evolve together. Splitting software without clarifying responsibility does not create independence. It creates distributed uncertainty. Sustainable service ownership requires clarity, continuity, and enough capacity to do the unglamorous work.

## Platform Work Should Reduce Cognitive Load

As a system becomes distributed, routine tasks can become harder. Engineers may need to understand more environments, more interactions, and more operational signals. Without shared practices, each service can develop its own conventions, forcing the team to relearn basic details whenever it crosses a boundary.

Platform work should address this burden. Its purpose is not to impose uniformity for its own sake, but to make the safe and understandable path the easy path. Common approaches to delivery and operations can reduce variation where variation adds no value, leaving teams free to focus on service-specific problems.

This matters because cognitive load is an architectural cost. A system may technically permit independent deployment while remaining mentally difficult to change. Engineers may spend their energy reconstructing operational context rather than improving the product.

The increase in deploy frequency suggests that the migration improved the mechanics of delivery. The incident pattern suggests that operational understanding had to develop as well. Those outcomes belong together: a delivery path is most effective when engineers can predict what will happen after they use it.

Good platform support is therefore quiet but consequential. It reduces repeated decisions, makes important signals visible, and helps teams respond consistently. It should simplify without hiding essential information.

The key question is whether engineers spend less effort on accidental complexity. If every service requires bespoke knowledge for routine work, the platform is not doing enough. If standards prevent necessary local choices, it is doing too much. The aim is not maximum standardization; it is useful standardization.

## Measure the Journey, Including the Uncomfortable Parts

The reported metrics make this migration credible because they include improvement and deterioration. Deploy frequency rose from 2 to 23 per week. Incidents rose from 4 to 9 per month before falling to 3. Together, these figures resist the simplistic conclusion that the migration was either an immediate triumph or a costly mistake.

Measurement should help a team understand trade-offs. Delivery frequency shows how often change reaches production. Incident trends show something about the reliability context in which that change occurs. Neither metric explains everything, but together they provide a richer picture than architecture documentation alone.

It is also important not to turn metrics into decoration. A higher deployment count is not automatically better if releases create disruption. A lower incident count is not automatically better if the team has stopped making necessary changes. Metrics need interpretation, and interpretation requires knowledge of the migration’s context.

The rollback in October 2025 adds qualitative evidence. It reminds the team that events behind the trend lines matter. Likewise, Ortiz’s quote captures a planning failure that no deployment metric could reveal.

A good migration review should therefore combine outcomes, operational experience, and engineering judgment. What improved? What became harder before it became easier? Which assumptions failed? Which costs remain? These questions create institutional memory and help prevent the next initiative from repeating avoidable mistakes.

Honest measurement is not about finding a single number that proves success. It is about making the consequences of change visible enough to guide better decisions.

## The Results Are Encouraging, but Not Universally Transferable

The results may not transfer to smaller teams. That limitation should be treated as central, not as a minor disclaimer.

This migration was carried out by a team of 14 engineers and resulted in 11 services. A smaller team may face a different balance between delivery benefits and operational overhead. Work that can be distributed across this team may become a continuous burden for a team with less capacity. The ability to support many services is not determined by architecture alone.

Smaller teams should therefore avoid copying the visible result while ignoring the conditions behind it. The relevant lesson is not “create 11 services” or “pursue 23 deployments per week.” It is to identify the actual constraints, make boundaries deliberately, invest in data and operations, and judge whether the organization can sustain what it builds.

The incident trajectory also warns against assuming that early disruption will always resolve in the same way. Here, incidents eventually fell to 3 per month. Another team could experience different constraints and a different outcome. A migration should not rely on the assumption that reliability will naturally recover after an initial decline.

Context is not an excuse to avoid change. It is a requirement for choosing the right change. A smaller team might benefit from a more limited extraction, stronger boundaries within an existing system, or operational improvements before broader decomposition. The best architecture is the one the team can understand, evolve, and support.

## Conclusion: Modernization Is a Capability, Not a Single Cutover

The migration from March 2025 to June 2026 shows why service adoption should be understood as sustained organizational learning. The company reached 11 services, increased deploy frequency from 2 to 23 per week, and ultimately reduced incidents to 3 per month. But it also experienced an increase from 4 to 9 incidents per month, one rollback in October 2025, and a major underestimation of data migration.

Those details form a more useful lesson than a polished success narrative. Architecture can unlock delivery, but it does not eliminate complexity. It moves complexity into data, interactions, ownership, and operations. Teams must follow it there.

The most durable practices are straightforward: begin with real problems, design boundaries around change, treat data as a first-class concern, and measure speed alongside reliability. Build recovery into delivery, assign ownership beyond deployment, and keep the system proportionate to the team responsible for it.

Ultimately, the goal is not to escape the monolith at any cost. It is to create a system that can change safely and a team that can operate it confidently. Services may help achieve that goal, but only when technical design and organizational capacity evolve together. A successful migration is not defined by how many services exist at the end. It is defined by whether the organization emerges better able to deliver, recover, and learn.