namespace Sunmeat.Synapse;

/// <summary>Small embedding vector utilities. Synapse does not provide a vector database or migrate spaces.</summary>
public static class EmbeddingMath
{
    /// <summary>
    /// Computes cosine similarity for vectors from the same model, revision, and dimension. Dimension mismatches,
    /// non-finite coordinates, and zero-norm vectors are rejected instead of returning a misleading score.
    /// </summary>
    public static float CosineSimilarity(ReadOnlySpan<float> left, ReadOnlySpan<float> right)
    {
        if (left.Length == 0)
        {
            throw new ArgumentException("Embedding vectors cannot be empty.", nameof(left));
        }

        if (left.Length != right.Length)
        {
            throw new ArgumentException("Embedding dimensions do not match. Never compare vectors from different embedding spaces.", nameof(right));
        }

        double dot = 0;
        double leftNorm = 0;
        double rightNorm = 0;
        for (var i = 0; i < left.Length; i++)
        {
            var a = left[i];
            var b = right[i];
            if (!float.IsFinite(a) || !float.IsFinite(b))
            {
                throw new ArgumentException("Embedding coordinates must be finite.");
            }

            dot += a * (double)b;
            leftNorm += a * (double)a;
            rightNorm += b * (double)b;
        }

        if (leftNorm == 0 || rightNorm == 0)
        {
            throw new ArgumentException("Cosine similarity is undefined for a zero-norm embedding vector.");
        }

        var result = dot / (Math.Sqrt(leftNorm) * Math.Sqrt(rightNorm));
        return (float)Math.Clamp(result, -1d, 1d);
    }
}
