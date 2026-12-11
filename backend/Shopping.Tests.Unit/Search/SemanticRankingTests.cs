using Shopping.Application.Common;
using Shopping.Application.Search;
using Shopping.Application.Search.Structured;
using static Shopping.Tests.Unit.Search.StructuredSearchTestData;

namespace Shopping.Tests.Unit.Search;

public sealed class SemanticRankingTests
{
    [Fact]
    public void Rank_percentile_is_one_for_the_closest_zero_for_the_farthest_and_ties_share_the_average_rank()
    {
        var s = StructuredSearchService.SemanticComponents([(10, 0.30), (11, 0.10), (12, 0.20), (13, 0.20), (14, 0.50)]);
        Assert.Equal(1.0, s[11]);                 // rank 1
        Assert.Equal(0.625, s[12]);               // ranks 2 and 3 tie → 2.5 → 1 − 1.5/4
        Assert.Equal(s[12], s[13]);
        Assert.Equal(0.25, s[10]);                // rank 4
        Assert.Equal(0.0, s[14]);                 // rank 5
        Assert.Equal(1.0, Assert.Single(StructuredSearchService.SemanticComponents([(7, 0.9)])).Value); // n = 1
        Assert.Empty(StructuredSearchService.SemanticComponents([]));
    }

    [Fact]
    public void Semantic_query_is_the_residual_need_and_text_requirements_are_used_only_without_it()
    {
        var withQuery = Normalizer().Normalize(new SearchArguments(
            [new WireBranch([C("category", "eq", "bags"), C("text", "match_text", "מתאים לטיסות")])], SemanticQuery: "  נוח ליום עבודה "), "m1", null);
        var need = SemanticNeed.Derive(withQuery)!;
        Assert.Equal(("נוח ליום עבודה", "semantic_query"), (need.Text, need.Source));

        var textOnly = Normalizer().Normalize(new SearchArguments(
            [new WireBranch([C("category", "eq", "bags"), C("text", "match_text", "מתאים לטיסות")])],
            Preferences: [C("text", "match_text", "מראה אלגנטי")]), "m1", null);
        Assert.Equal(("מתאים לטיסות ; מראה אלגנטי", "text_requirements"), (SemanticNeed.Derive(textOnly)!.Text, SemanticNeed.Derive(textOnly)!.Source));

        // Exact filters (price, colors, codes) are never turned into a semantic query.
        Assert.Null(SemanticNeed.Derive(Normalize(C("category", "eq", "bags"), C("effective_price", "lte", "300"))));
    }

    [Fact]
    public void Query_key_binds_the_vector_to_the_exact_text_in_canonical_unicode_form()
    {
        Assert.Equal(SemanticNeed.QueryKey("קפהָ"), SemanticNeed.QueryKey("קפהָ".Normalize(System.Text.NormalizationForm.FormD)));
        Assert.NotEqual(SemanticNeed.QueryKey("נוח ליום עבודה"), SemanticNeed.QueryKey("נוח לטיול"));
        Assert.Matches("^q-[0-9a-f]{16}$", SemanticNeed.QueryKey("x"));
    }

    [Fact]
    public void Embedding_space_is_model_dimensions_and_profile_and_a_vector_from_another_space_is_a_conflict()
    {
        var space = new EmbeddingSpaceOptions { Model = "gemini-embedding-2", Dimensions = 768, Profile = "task-prefix-v1" };
        space.Validate();
        Assert.Equal("gemini-embedding-2/768/task-prefix-v1", space.Id);
        space.Require("gemini-embedding-2", 768, "task-prefix-v1");
        Assert.Equal("embedding_space_mismatch", Assert.Throws<ConflictException>(() => space.Require("gemini-embedding-2", 768, "task-type-v1")).Code);
        Assert.Equal("embedding_space_mismatch", Assert.Throws<ConflictException>(() => space.Require("text-embedding-x", 768, "task-prefix-v1")).Code);
        Assert.Throws<ConflictException>(() => space.Require(null, 768, null));
        // The vector column has a fixed dimension: another dimension is a startup error, not a runtime surprise.
        Assert.Throws<InvalidOperationException>(() => new EmbeddingSpaceOptions { Dimensions = 1536 }.Validate());
        Assert.Throws<InvalidOperationException>(() => new EmbeddingSpaceOptions { Profile = "a/b" }.Validate());
    }
}
