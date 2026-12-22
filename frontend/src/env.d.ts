/// <reference types="vite/client" />

interface ImportMetaEnv {
  /** Base URL of CandidateSearch.Api, e.g. http://localhost:5000. See .env.example. */
  readonly VITE_API_BASE_URL?: string;
}

interface ImportMeta {
  readonly env: ImportMetaEnv;
}
