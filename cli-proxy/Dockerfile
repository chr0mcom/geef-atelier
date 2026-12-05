FROM python:3.12-slim

# Install Node.js (for claude and codex CLIs which are npm packages).
RUN apt-get update && apt-get install -y --no-install-recommends \
        curl \
        ca-certificates \
    && curl -fsSL https://deb.nodesource.com/setup_22.x | bash - \
    && apt-get install -y --no-install-recommends nodejs \
    && apt-get clean && rm -rf /var/lib/apt/lists/*

# Install claude, codex, gemini and kimi CLIs globally. kimi is pinned: the gateway depends on how
# that release handles tool settings, summarising and its session transcript (src/kimi_adapter.py).
# Raise KIMI_CODE_VERSION only together with a check of those points.
ARG KIMI_CODE_VERSION=2.9.0
RUN npm install -g @anthropic-ai/claude-code @openai/codex @google/gemini-cli \
        @moonshot-ai/kimi-code@${KIMI_CODE_VERSION} \
    && kimi --version

# Install Python dependencies (runtime only; the tests run outside the image).
WORKDIR /app
COPY pyproject.toml .
RUN pip install --no-cache-dir .

# Copy source.
COPY src/ ./src/

# Auth directories — expected to be volume-mounted in production.
RUN mkdir -p /auth/claude /auth/codex /auth/gemini /auth/kimi

# Workspace root for document-mode ephemeral workspaces.
RUN mkdir -p /work

EXPOSE 8090

ENV PYTHONPATH=/app/src
ENV CLAUDE_HOME=/auth/claude
ENV CODEX_HOME=/auth/codex
ENV KIMI_HOME=/auth/kimi

HEALTHCHECK --interval=30s --timeout=10s --retries=3 --start-period=30s \
    CMD curl -f http://localhost:8090/health || exit 1

CMD ["uvicorn", "main:app", "--host", "0.0.0.0", "--port", "8090"]
