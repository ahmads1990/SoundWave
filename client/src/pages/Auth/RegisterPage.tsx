import { AlertCircle, CheckCircle2, Lock, Mail, User } from 'lucide-react';
import React, { useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { Button } from '../../components/common/Button';
import { Input } from '../../components/common/Input';
import { useAuth } from '../../contexts/AuthContext';

const COUNTRY_OPTIONS = [
  { id: 186, name: 'United States' },
  { id: 185, name: 'United Kingdom' },
  { id: 32, name: 'Canada' },
  { id: 9, name: 'Australia' },
  { id: 65, name: 'Germany' },
  { id: 61, name: 'France' },
  { id: 52, name: 'Egypt' },
  { id: 151, name: 'Saudi Arabia' },
  { id: 184, name: 'United Arab Emirates' },
  { id: 77, name: 'India' },
];

export const RegisterPage: React.FC = () => {
  const navigate = useNavigate();
  const { register } = useAuth();
  const [firstName, setFirstName] = useState('');
  const [lastName, setLastName] = useState('');
  const [displayName, setDisplayName] = useState('');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [confirmPassword, setConfirmPassword] = useState('');
  const [dateOfBirth, setDateOfBirth] = useState('');
  const [gender, setGender] = useState<number>(0);
  const [countryId, setCountryId] = useState<number>(186);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setError(null);

    if (password !== confirmPassword) {
      setError('Passwords do not match.');
      return;
    }

    if (password.length < 8) {
      setError('Password must be at least 8 characters long.');
      return;
    }

    try {
      setLoading(true);
      await register({
        email,
        password,
        firstName,
        lastName,
        displayName,
        dateOfBirth: dateOfBirth || undefined,
        gender,
        countryId,
      });
      navigate('/login');
    } catch (err: unknown) {
      const msg = err instanceof Error ? err.message : 'Registration failed. Please try again.';
      setError(msg);
    } finally {
      setLoading(false);
    }
  };

  return (
    <div className="space-y-6">
      <div className="text-center space-y-2">
        <h1 className="text-3xl font-black text-white tracking-tight">Sign up to start listening</h1>
        <p className="text-xs text-spotify-muted">Create your free SoundWave account today</p>
      </div>

      {error && (
        <div className="flex items-center gap-2.5 p-3 rounded-md bg-red-900/40 border border-red-500/50 text-red-200 text-xs font-medium animate-in fade-in">
          <AlertCircle className="w-4 h-4 flex-shrink-0" />
          <span>{error}</span>
        </div>
      )}

      <form onSubmit={handleSubmit} className="space-y-4">
        <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
          <Input
            label="First name"
            type="text"
            placeholder="First name"
            value={firstName}
            onChange={(e) => setFirstName(e.target.value)}
            icon={<User className="w-4 h-4" />}
            autoComplete="given-name"
            required
          />
          <Input
            label="Last name"
            type="text"
            placeholder="Last name"
            value={lastName}
            onChange={(e) => setLastName(e.target.value)}
            icon={<User className="w-4 h-4" />}
            autoComplete="family-name"
            required
          />
        </div>

        <Input
          label="Display name"
          type="text"
          placeholder="What should we call you?"
          value={displayName}
          onChange={(e) => setDisplayName(e.target.value)}
          icon={<User className="w-4 h-4" />}
          autoComplete="nickname"
          required
        />

        <Input
          label="Email address"
          type="email"
          placeholder="name@domain.com"
          value={email}
          onChange={(e) => setEmail(e.target.value)}
          icon={<Mail className="w-4 h-4" />}
          autoComplete="email"
          required
        />

        <div className="grid grid-cols-1 sm:grid-cols-3 gap-3">
          <Input
            label="Date of birth"
            type="date"
            value={dateOfBirth}
            onChange={(e) => setDateOfBirth(e.target.value)}
            autoComplete="bday"
          />

          <div className="flex flex-col gap-1.5">
            <label className="text-xs font-semibold text-white tracking-wide">Gender</label>
            <select
              value={gender}
              onChange={(e) => setGender(Number(e.target.value))}
              className="w-full rounded-md bg-[#121212] border border-[#727272] hover:border-white focus:border-white px-3 py-2.5 text-sm text-white focus:outline-none"
            >
              <option value={0}>Male</option>
              <option value={1}>Female</option>
              <option value={2}>Other</option>
            </select>
          </div>

          <div className="flex flex-col gap-1.5">
            <label className="text-xs font-semibold text-white tracking-wide">Country</label>
            <select
              value={countryId}
              onChange={(e) => setCountryId(Number(e.target.value))}
              className="w-full rounded-md bg-[#121212] border border-[#727272] hover:border-white focus:border-white px-3 py-2.5 text-sm text-white focus:outline-none"
            >
              {COUNTRY_OPTIONS.map((c) => (
                <option key={c.id} value={c.id}>
                  {c.name}
                </option>
              ))}
            </select>
          </div>
        </div>

        <Input
          label="Create a password"
          type="password"
          placeholder="At least 8 characters"
          value={password}
          onChange={(e) => setPassword(e.target.value)}
          icon={<Lock className="w-4 h-4" />}
          autoComplete="new-password"
          required
        />

        <Input
          label="Confirm password"
          type="password"
          placeholder="Repeat your password"
          value={confirmPassword}
          onChange={(e) => setConfirmPassword(e.target.value)}
          icon={<Lock className="w-4 h-4" />}
          autoComplete="new-password"
          required
        />

        <div className="space-y-2 pt-2">
          <div className="flex items-start gap-2 text-xs text-spotify-muted">
            <CheckCircle2 className="w-4 h-4 text-spotify-green flex-shrink-0 mt-0.5" />
            <span>High-quality streaming music and playlists</span>
          </div>
          <div className="flex items-start gap-2 text-xs text-spotify-muted">
            <CheckCircle2 className="w-4 h-4 text-spotify-green flex-shrink-0 mt-0.5" />
            <span>Artist profile application and release management</span>
          </div>
        </div>

        <Button
          type="submit"
          variant="primary"
          size="lg"
          className="w-full mt-4"
          isLoading={loading}
        >
          Sign Up
        </Button>
      </form>

      <div className="border-t border-white/10 pt-6 text-center text-xs text-spotify-muted">
        <span>Already have an account? </span>
        <Link to="/login" className="text-white font-bold hover:underline hover:text-spotify-green">
          Log in here
        </Link>
      </div>
    </div>
  );
};
