import React from 'react';
import { Link } from 'react-router-dom';
import PageContent from './PageContent';
import PageContentBody from './PageContentBody';

// A path the UI has no page for
function NotFoundPage() {
  return (
    <PageContent title="Not found">
      <PageContentBody>
        <p>
          This page does not exist. <Link to="/">Back to the search</Link>.
        </p>
      </PageContentBody>
    </PageContent>
  );
}

export default NotFoundPage;
