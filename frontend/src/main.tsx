import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import App from './App';
import { API_BASE_URL } from './config';
import './index.css';

const container = document.getElementById('root');
if (container === null) throw new Error('index.html is missing the #root element.');

createRoot(container).render(
  <StrictMode>
    {API_BASE_URL === null ? (
      <main className="login">
        <div className="card">
          <h1>Configuration missing</h1>
          <p className="notice error" role="alert">
            VITE_API_BASE_URL is not set. Copy <code>.env.example</code> to <code>.env</code> and restart the dev
            server.
          </p>
        </div>
      </main>
    ) : (
      <App />
    )}
  </StrictMode>,
);
