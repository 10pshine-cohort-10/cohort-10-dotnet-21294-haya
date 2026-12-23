import { useEffect, type ReactNode } from 'react';
import { Brand } from '../components/Layout';

/** Split screen used by the login and register pages. */
export function AuthLayout({
  title,
  subtitle,
  children,
}: {
  title: string;
  subtitle: string;
  children: ReactNode;
}) {
  useEffect(() => {
    document.title = `${title} · Docket`;
  }, [title]);

  return (
    <div className="auth">
      <section className="auth__panel" aria-hidden="true">
        <Brand />
        <div className="auth__pitch">
          <p className="eyebrow eyebrow--light">Plan · assign · finish</p>
          <p className="auth__headline">
            Every task,
            <br />
            <em>one</em> clear docket.
          </p>
        </div>
        <ul className="auth__ticket-stack">
          <li className="ticket ticket--done">
            <span className="ticket__check" />
            Draft sprint goals
          </li>
          <li className="ticket ticket--progress">
            <span className="ticket__check" />
            Review API security checklist
          </li>
          <li className="ticket">
            <span className="ticket__check" />
            Prepare demo for mentors
          </li>
        </ul>
      </section>

      <main className="auth__main">
        <div className="auth__card">
          <div className="auth__mobile-brand">
            <Brand />
          </div>
          <h1 className="auth__title">{title}</h1>
          <p className="auth__subtitle">{subtitle}</p>
          {children}
        </div>
      </main>
    </div>
  );
}
