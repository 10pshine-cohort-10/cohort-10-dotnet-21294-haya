import { useEffect } from 'react';
import { Link } from 'react-router-dom';

export function NotFoundPage() {
  useEffect(() => {
    document.title = 'Page not found · Docket';
  }, []);

  return (
    <div className="not-found">
      <p className="not-found__code" aria-hidden="true">
        404
      </p>
      <h1 className="page-title">This page is not on the docket</h1>
      <p className="muted">The link may be old, or the page has moved.</p>
      <Link to="/" className="btn btn--primary">
        Go to dashboard
      </Link>
    </div>
  );
}
