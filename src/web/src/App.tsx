import { useCallback, useEffect, useState } from 'react';
import { api, getUserId, setUserId, type DocType, type Row, type User } from './api';
import { Designer } from './pages/Designer';
import { DetailPage } from './pages/Detail';
import { DocumentList } from './pages/Documents';

/** Adres çubuğundaki #/... kısmı: #/inbox, #/request, #/request/3, #/offer, #/designer */
function useRoute() {
  const read = () => location.hash.replace(/^#\//, '') || 'inbox';
  const [route, setRoute] = useState(read);
  useEffect(() => {
    const onChange = () => setRoute(read());
    addEventListener('hashchange', onChange);
    return () => removeEventListener('hashchange', onChange);
  }, []);
  return route;
}

export function App() {
  const route = useRoute();
  const [page, id] = route.split('/');
  const [users, setUsers] = useState<User[]>([]);
  const [me, setMe] = useState(getUserId);
  const [inboxCount, setInboxCount] = useState(0);
  const [error, setError] = useState('');

  const refreshInbox = useCallback(() => {
    api<Row[]>('/inbox').then(rows => setInboxCount(rows.length)).catch(e => setError(e.message));
  }, []);
  useEffect(() => { api<User[]>('/users').then(setUsers).catch(e => setError(e.message)); }, []);
  useEffect(refreshInbox, [refreshInbox, me, route]);

  const switchUser = (userId: number) => { setUserId(userId); setMe(userId); };
  const user = users.find(u => u.id === me);
  const link = (to: string, label: string, count = 0) => (
    <a href={`#/${to}`} aria-current={page === to ? 'page' : undefined}>
      {label}{count > 0 && <b className="count">{count}</b>}
    </a>
  );

  return (
    <div className="app">
      <header>
        <h1>Satın Alma</h1>
        <nav>
          {link('inbox', 'Görevlerim', inboxCount)}
          {link('request', 'Talepler')}
          {link('offer', 'Teklifler')}
          {link('designer', 'Akış tasarımcısı')}
        </nav>
        <label className="user">
          <span>Deneme kullanıcısı</span>
          <select value={me} onChange={e => switchUser(Number(e.target.value))}>
            {users.map(u => <option key={u.id} value={u.id}>{u.name}, {u.title}</option>)}
          </select>
        </label>
      </header>
      {error && <p className="alert">{error}</p>}
      {user && (
        <main key={me} className={page === 'designer' ? 'wide' : ''}>
          {page === 'designer' ? <Designer user={user} />
            : id ? <DetailPage key={route} type={page as DocType} id={Number(id)} users={users} onSwitchUser={switchUser} onChanged={refreshInbox} />
            : <DocumentList key={page} view={page as 'inbox' | DocType} user={user} />}
        </main>
      )}
    </div>
  );
}
