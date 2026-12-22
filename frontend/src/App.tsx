import { BrowserRouter, Navigate, Route, Routes } from 'react-router';
import { RequireAuth } from './components/RequireAuth';
import CandidateSearch from './pages/CandidateSearch';
import Login from './pages/Login';

export default function App() {
  return (
    <BrowserRouter>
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
