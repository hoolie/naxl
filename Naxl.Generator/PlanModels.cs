namespace Naxl.Generator;

abstract record PlanModel;

sealed record Empty : PlanModel;

sealed record SourcePlan(FromDependency Node) : PlanModel;

sealed record MapPlan(PlanModel Input, ProjectionDependency MapNode) : PlanModel;

sealed record BindPlan(PlanModel Input, FromDependency BindNode) : PlanModel;

sealed record ZipPlan(PlanModel Left, PlanModel Right) : PlanModel;

sealed record WherePlan(PlanModel Input, WhereDependency Node) : PlanModel;
