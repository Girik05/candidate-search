import { BrowserRouter, Navigate, Route, Routes } from 'react-router';
import { RequireAuth } from './components/RequireAuth';
import { UnauthorizedRedirect } from './components/UnauthorizedRedirect';
import CandidateSearch from './pages/CandidateSearch';
import Login from './pages/Login';

export default function App() {
  return (
    <BrowserRouter>
      <UnauthorizedRedirect />
      <Routes>
        <Route path="/login" element={<Login />} />
        <Route
          path="/search"
          element={
            <RequireAuth>
              <CandidateSearch />
            </RequireAuth>
          }
        />
        <Route path="*" element={<Navigate to="/search" replace />} />
      </Routes>
    </BrowserRouter>
  );
}
