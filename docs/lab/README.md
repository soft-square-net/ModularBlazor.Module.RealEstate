# Lab run of the review workflow on the real engine

`ListingReviewLab.cs.txt` is a test for **Module.Elsa's** integration test project (it needs Docker for PostgreSQL). It is kept here as a record of the lab run, not built
by this repo. To repeat it: in a checkout of Module.Elsa put the file in `tests/WebApi.Modules.Elsa.IntegrationTests/Lab/` as `ListingReviewLab.cs`, copy
`src/WebApi.Modules.RealEstate.Web/Workflows/listing-review.v1.json` next to it, dump the module's declaration (`ReviewWorkflow.Declaration`, serialized with
`JsonSerializerOptions.Web`) as `realestate-workflows.json` there too, add `<None Include="Lab\*.json" CopyToOutputDirectory="PreserveNewest" />` to that project, and run
`dotnet test --filter ListingReviewLab`.

The faked part is the module (a handler that answers the catalog, the confirm routes, the approvers route and the commands); the engine, its database, the default-workflow
import and Ask user tasks are real. Result of the run (2026-12-23, Module.Elsa main): approve publishes with the version asked about, the note, the decider and the area;
"Not approved" asks for a reason, then returns; withdrawing ends the run and withdraws its question; an edit ends the run and the module's new submission asks again
about the new version. Found by it: a module's default workflow id must start with the module id (`realestate-listing-review`), and a flowchart cannot restart a waiting
question by looping back to it (the activity has two incoming connections and then never starts), which is why an edit ends the run and the module starts a new one.
