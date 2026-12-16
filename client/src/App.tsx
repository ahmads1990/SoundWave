import React from 'react';
import { BrowserRouter, Navigate, Route, Routes } from 'react-router-dom';
import { AuthLayout } from './components/layout/AuthLayout';
import { ProtectedRoute } from './components/common/ProtectedRoute';
import { MainLayout } from './components/layout/MainLayout';
import { AuthProvider } from './contexts/AuthContext';
import { PlayerProvider } from './contexts/PlayerContext';
import { AlbumDetailPage } from './pages/Album/AlbumDetailPage';
import { ArtistDetailPage } from './pages/Artist/ArtistDetailPage';
import { ForgotPasswordPage } from './pages/Auth/ForgotPasswordPage';
import { LoginPage } from './pages/Auth/LoginPage';
import { RegisterPage } from './pages/Auth/RegisterPage';
import { ResetPasswordPage } from './pages/Auth/ResetPasswordPage';
import { HomePage } from './pages/Home/HomePage';
import { LibraryPage } from './pages/Library/LibraryPage';
import { NotFoundPage } from './pages/NotFound/NotFoundPage';
import { PlaylistDetailPage } from './pages/Playlist/PlaylistDetailPage';
import { ProfilePage } from './pages/Profile/ProfilePage';
import { SearchPage } from './pages/Search/SearchPage';
import { ArtistStudioPage } from './pages/Studio/ArtistStudioPage';
import { ReleaseEditorPage } from './pages/Studio/ReleaseEditorPage';

export const App: React.FC = () => {
  return (
    <AuthProvider>
      <PlayerProvider>
        <BrowserRouter>
          <Routes>
            {/* Spotify Main App Layout */}
            <Route element={<MainLayout />}>
              <Route path="/" element={<HomePage />} />
              <Route path="/search" element={<SearchPage />} />
              <Route element={<ProtectedRoute />}>
                <Route path="/library" element={<LibraryPage />} />
                <Route path="/profile" element={<ProfilePage />} />
              </Route>
              <Route element={<ProtectedRoute allowedRoles={['Artist']} />}>
                <Route path="/studio" element={<ArtistStudioPage />} />
                <Route path="/studio/releases/:albumId" element={<ReleaseEditorPage />} />
              </Route>
              <Route path="/playlist/:id" element={<PlaylistDetailPage />} />
              <Route path="/album/:id" element={<AlbumDetailPage />} />
              <Route path="/artist/:id" element={<ArtistDetailPage />} />
              <Route path="/track/:id" element={<PlaylistDetailPage />} />
            </Route>

            {/* Centered Auth Card Layout */}
            <Route element={<AuthLayout />}>
              <Route path="/login" element={<LoginPage />} />
              <Route path="/register" element={<RegisterPage />} />
              <Route path="/forgot-password" element={<ForgotPasswordPage />} />
              <Route path="/reset-password" element={<ResetPasswordPage />} />
            </Route>

            {/* 404 Route */}
            <Route path="/404" element={<NotFoundPage />} />
            <Route path="*" element={<Navigate to="/404" replace />} />
          </Routes>
        </BrowserRouter>
      </PlayerProvider>
    </AuthProvider>
  );
};
